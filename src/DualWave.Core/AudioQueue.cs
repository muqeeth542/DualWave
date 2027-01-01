namespace DualWave.Core;

// Float32 stereo frames; the queue owns samples, has a fixed capacity, and never waits on a producer.
public sealed class AudioQueue
{
    private readonly float[] data;
    private readonly object gate = new();
    private int start, count;
    private readonly ClockControl clock;
    private double phase;
    public (int TargetMs, int Ppm, long Recoveries) Timing
    {
        get { lock (gate) return (clock.TargetMs, clock.Ppm, clock.Recoveries); }
    }
    private float currentGain;
    private long droppedFrames, silenceFrames;
    private int delayFrames;
    private float level, inputPeak, inputHold, outputHold;
    // Hold even a single-frame transient between dashboard refreshes.
    public (float Input, float Output) TakePeaks()
    {
        lock (gate)
        {
            var peaks = (inputHold, outputHold);
            inputHold = outputHold = 0;
            return peaks;
        }
    }
    private readonly BufferProfile profile;
    public float InputPeak { get { lock (gate) return inputPeak; } }
    private float gain = .5f;
    private bool primed;
    private long lastEnqueue;
    public int SampleRate { get; }
    public int CapacityFrames => data.Length / 2;
    public AudioQueue(int sampleRate, int capacityMs = 1200, BufferProfile? profile = null, bool adaptive = false)
    {
        if (sampleRate < 8000 || sampleRate > 192000 || capacityMs < 600) throw new ArgumentOutOfRangeException();
        SampleRate = sampleRate;
        this.profile = profile ?? BufferProfile.Stable;
        clock = new ClockControl(sampleRate, this.profile, adaptive);
        data = new float[checked((int)((long)sampleRate * capacityMs / 1000) * 2)];
        DelayMs = 0;
    }
    public int DelayMs
    {
        get { lock (gate) return (int)Math.Round(1000d * delayFrames / SampleRate); }
        set { lock (gate) { int n = (int)((long)Math.Clamp(value, 0, 500) * SampleRate / 1000); if (n != delayFrames) { delayFrames = n; Reset(); } } }
    }
    public float Gain { get { lock (gate) return gain; } set { lock (gate) gain = float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0; } }
    public (double BufferedMs, long Dropped, long Silence, float Level) Stats
    {
        get { lock (gate) return (1000d * count / 2 / SampleRate, droppedFrames, silenceFrames, level); }
    }
    public void Enqueue(ReadOnlySpan<float> samples)
    {
        lock (gate)
        {
            int n = samples.Length & ~1;
            if (n > data.Length) { droppedFrames += (n - data.Length) / 2; samples = samples.Slice(n - data.Length, data.Length); n = data.Length; }
            inputPeak = 0;
            foreach (float s in samples[..n])
                if (float.IsFinite(s)) inputPeak = Math.Max(inputPeak, Math.Abs(s));
            inputHold = Math.Max(inputHold, inputPeak);
            int excess = Math.Max(0, count + n - data.Length);
            Drop(excess);
            int end = (start + count) % data.Length;
            int first = Math.Min(n, data.Length - end);
            samples[..first].CopyTo(data.AsSpan(end));
            samples.Slice(first, n - first).CopyTo(data);
            count += n; if (n > 0) lastEnqueue = Environment.TickCount64;
        }
    }
    private void Drop(int n)
    {
        if (n <= 0) return;
        start = (start + n) % data.Length;
        count -= n;
        droppedFrames += n / 2;
        phase = 0;
        clock.Reset(false);
        primed = false;
        currentGain = 0;
    }
    // Reads exactly the requested number of samples, inserting silence when insufficient data
    // exists and preserving the requested delay. No repeated playback/backlog on long silence.
    public void Read(Span<float> output)
    {
        output.Clear();
        lock (gate)
        {
            int demand = output.Length & ~1;
            int requestedDelay = delayFrames * 2;
            int maxBacklog = Math.Min(data.Length, requestedDelay + (SampleRate * profile.CeilingMs / 1000) * 2);
            if (count > maxBacklog) Drop((count - maxBacklog) & ~1);
            // A returning packet can increase the adaptive target. Use the updated target
            // even when that one packet alone would satisfy the original prefill.
            clock.Observe(count / 2, demand / 2, primed, delayFrames);
            if (!primed && count > 0)
            {
                int prefill = (SampleRate * clock.TargetMs / 1000) * 2;
                long tailTimeout = clock.TargetMs + profile.CaptureMs + 1000L * delayFrames / SampleRate;
                primed = count >= requestedDelay + prefill || Environment.TickCount64 - lastEnqueue >= tailTimeout;
            }
            int take = primed ? Math.Min(demand, count) & ~1 : 0;
            double stepFrames = take == demand && count >= demand + 4 + demand / 1000 ? 1 + clock.Ppm / 1_000_000d : 1;
            double position = phase;
            float peak = 0;
            float step = 1f / Math.Max(1, SampleRate / 100); // 10ms gain ramp
            for (int i = 0; i < take; i += 2, position += stepFrames)
            {
                currentGain += Math.Clamp(gain - currentGain, -step, step);
                int frame = (int)position;
                int left = (start + 2 * frame) % data.Length;
                float fraction = (float)(position - frame);
                for (int c = 0; c < 2; c++)
                {
                    int index = left + c;
                    float s = data[index];
                    if (fraction > 0 && 2 * (frame + 1) < count)
                        s += (data[(index + 2) % data.Length] - s) * fraction;
                    float v = float.IsFinite(s) ? Math.Clamp(s * currentGain, -1, 1) : 0;
                    output[i + c] = v; peak = Math.Max(peak, Math.Abs(v));
                }
            }
            int consumed = Math.Min(count, (int)position * 2);
            phase = position - (int)position;
            start = (start + consumed) % data.Length;
            count -= consumed;
            if (take < demand)
            {
                phase = 0;
                silenceFrames += (demand - take) / 2;
                primed = false; currentGain = 0;
            }
            level = peak;
            outputHold = Math.Max(outputHold, peak);
        }
    }
    public void Reset() { lock (gate) { phase = 0; clock.Reset(true); start = count = 0; primed = false; currentGain = level = inputPeak = inputHold = outputHold = 0; } }
}

public static class RoutingRules
{
    public static void Validate(string? source, string? destination, string? defaultId)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(destination))
            throw new InvalidOperationException("Choose two available outputs.");
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose two different outputs.");
        if (!string.Equals(source, defaultId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Set output A as your Windows default sound device, then refresh.");
    }
}





