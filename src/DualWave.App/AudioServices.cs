using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using DualWave.Core;

namespace DualWave.App;

public sealed record Endpoint(string Id, string Name, bool IsDefault)
{
    public string Label => Name + (IsDefault ? "  • Default" : "");
}

public static class Devices
{
    public static bool RouteAvailable(IEnumerable<Endpoint> devices, string a, string b) =>
        !string.Equals(a, b, StringComparison.OrdinalIgnoreCase) &&
        devices.Any(d => d.Id == a && d.IsDefault) && devices.Any(d => d.Id == b);

    public static string? DefaultId()
    {
        using var e = new MMDeviceEnumerator();
        try { using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); return d.ID; }
        catch { return null; }
    }
    public static List<Endpoint> List()
    {
        using var e = new MMDeviceEnumerator();
        string? defaultId;
        try { using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); defaultId = d.ID; }
        catch { defaultId = null; }
        using var all = e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        var result = new List<Endpoint>();
        foreach (var d in all)
        {
            using (d) result.Add(new Endpoint(d.ID, d.FriendlyName, d.ID == defaultId));
        }
        return result.OrderByDescending(x => x.IsDefault).ThenBy(x => x.Name).ToList();
    }
    public static int Rate(MMDevice d)
    {
        using var client = d.CreateAudioClient();
        return client.MixFormat.SampleRate;
    }
}

public sealed class QueueProvider(AudioQueue queue) : IWaveProvider
{
    private int reads;
    public bool Running => Volatile.Read(ref reads) >= 3;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(queue.SampleRate, 2);
    public int Read(Span<byte> buffer)
    {
        buffer.Clear();
        if (reads < 3) Interlocked.Increment(ref reads);
        queue.Read(MemoryMarshal.Cast<byte, float>(buffer[..(buffer.Length / 8 * 8)]));
        return buffer.Length;
    }
}

// Short, quiet, non-musical test signal with fades to avoid sound bursts.
public sealed class ToneProvider(int rate) : IWaveProvider
{
    private int frame;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
    public int Read(Span<byte> buffer)
    {
        int maximum = rate * 3;
        int n = Math.Min(buffer.Length / 8, maximum - frame);
        if (n <= 0) return 0;
        var samples = MemoryMarshal.Cast<byte, float>(buffer[..(n * 8)]);
        for (int i = 0; i < n; i++, frame++)
        {
            double t = frame / (double)rate;
            double phase = t % 0.6;
            float signal = 0;
            if (phase < 0.20)
            {
                double env = Math.Clamp(Math.Min(phase, 0.20 - phase) / 0.02, 0, 1);
                signal = (float)(Math.Sin(2 * Math.PI * 440 * t) * env * .05);
            }
            samples[2 * i] = samples[2 * i + 1] = signal;
        }
        return n * 8;
    }
}

public sealed class Mirror : IDisposable
{
    private MMDeviceEnumerator? enumerator;
    private MMDevice? a, b;
    private WasapiRecorder? capture;
    private WasapiPlayer? player;
    private volatile bool disposing;
    public AudioQueue? Queue { get; private set; }
    public event Action<string>? Failed;
    private string? startupFailure;
    public string? StartupFailure => Volatile.Read(ref startupFailure);
    private void ReportFailure(string text) { Volatile.Write(ref startupFailure, text); if (!disposing) Failed?.Invoke(text); }
    public string SourceId { get; }
    public string DestinationId { get; }
    public Mirror(string source, string dest) { SourceId = source; DestinationId = dest; }
    public (double CaptureMs, double RenderMs) Padding =>
        (capture?.CurrentLatency.TotalMilliseconds ?? 0, player?.CurrentLatency.TotalMilliseconds ?? 0);

    public void Start(float gain, int delayMs, BufferProfile? profile = null, CancellationToken token = default, bool adaptive = true)
    {
        token.ThrowIfCancellationRequested();
        RoutingRules.Validate(SourceId, DestinationId, Devices.DefaultId());
        try
        {
            enumerator = new MMDeviceEnumerator();
            a = enumerator.GetDevice(SourceId);
            b = enumerator.GetDevice(DestinationId);
            if (a.State != DeviceState.Active || b.State != DeviceState.Active) throw new InvalidOperationException("Both outputs must be active.");
            RoutingRules.Validate(a.ID, b.ID, Devices.DefaultId());
            profile ??= BufferProfile.Balanced;
            int rate = Devices.Rate(b);
            var format = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
            Queue = new AudioQueue(rate, profile: profile, adaptive: adaptive) { Gain = gain, DelayMs = delayMs };
            capture = new WasapiRecorderBuilder().WithDevice(a).WithLoopbackCapture().WithFormat(format).WithSharedMode().WithBufferLength(profile.CaptureMs).Build();
            var actual = capture.WaveFormat;
            if (actual.SampleRate != rate || actual.Channels != 2 || actual.BitsPerSample != 32 || actual.Encoding != WaveFormatEncoding.IeeeFloat)
                throw new InvalidOperationException($"Capture format is unsupported: {actual}.");
            capture.DataAvailable += (buffer, flags, devicePosition, qpcPosition) =>
            {
                if (!disposing) Queue.Enqueue(MemoryMarshal.Cast<byte, float>(buffer[..(buffer.Length / 8 * 8)]));
            };
            capture.RecordingStopped += (s, e) => { if (!disposing) ReportFailure(e.Exception?.Message ?? "Source capture stopped."); };
            player = new WasapiPlayerBuilder().WithDevice(b).WithSharedMode().WithLatency(profile.RenderMs).Build();
            var provider = new QueueProvider(Queue);
            player.Init(provider);
            player.PlaybackStopped += (s, e) => { if (!disposing) ReportFailure(e.Exception?.Message ?? "Secondary playback stopped."); };
            RoutingRules.Validate(a.ID, b.ID, Devices.DefaultId());
            player.Play();
            // Let B drain its initial silence before A starts accumulating packets.
            // Only the startup worker waits. Neither audio callback waits for the other stream.
            if (!SpinWait.SpinUntil(() => token.IsCancellationRequested || provider.Running || StartupFailure != null, 2500) || StartupFailure != null)
                throw new InvalidOperationException(StartupFailure ?? "Secondary output did not start. Reconnect B and try again.");
            RoutingRules.Validate(a.ID, b.ID, Devices.DefaultId());
            token.ThrowIfCancellationRequested();
            capture.StartRecording();
        }
        catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        disposing = true;
        try { capture?.Dispose(); } catch { }
        try { player?.Dispose(); } catch { }
        capture = null; player = null;
        Queue?.Reset();
        try { a?.Dispose(); } catch { }
        try { b?.Dispose(); } catch { }
        try { enumerator?.Dispose(); } catch { }
        a = null; b = null; enumerator = null;
    }
}

public static class Probe
{
    public static async Task PlayAsync(string[] ids, CancellationToken token)
    {
        if (ids.Length == 0 || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length) throw new InvalidOperationException("Select different outputs.");
        using var e = new MMDeviceEnumerator();
        var devices = new List<MMDevice>();
        var players = new List<WasapiPlayer>();
        var completions = new List<Task>();
        try
        {
            foreach (string id in ids)
            {
                var device = e.GetDevice(id); devices.Add(device);
                if (device.State != DeviceState.Active) throw new InvalidOperationException("Output is no longer active.");
                var p = new WasapiPlayerBuilder().WithDevice(device).WithSharedMode().WithLatency(150).Build(); players.Add(p);
                p.Init(new ToneProvider(Devices.Rate(device)));
                var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                p.PlaybackStopped += (s, args) => { if (args.Exception is null) tcs.TrySetResult(); else tcs.TrySetException(args.Exception); };
                completions.Add(tcs.Task);
            }
            token.ThrowIfCancellationRequested();
            foreach (var p in players) p.Play();
            await Task.WhenAll(completions).WaitAsync(TimeSpan.FromSeconds(9), token).ConfigureAwait(false);
        }
        finally
        {
            foreach (var p in players) try { p.Dispose(); } catch { }
            foreach (var d in devices) try { d.Dispose(); } catch { }
        }
    }
}





