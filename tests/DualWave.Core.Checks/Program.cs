using DualWave.Core;
int passed = 0;
void Check(string name, Action test) { test(); Console.WriteLine("PASS " + name); passed++; }
void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
void Reject(Action action) { try { action(); throw new Exception("Expected rejection"); } catch (InvalidOperationException) { } }
Check("routing validates correct distinct default", () => RoutingRules.Validate("A", "B", "A"));
Check("reject identical/missing/wrong default", () => { Reject(() => RoutingRules.Validate("A", "A", "A")); Reject(() => RoutingRules.Validate(null, "B", "A")); Reject(() => RoutingRules.Validate("A", "B", "C")); });
Check("empty queue zero-fills", () => { var q = new AudioQueue(48000); float[] dst = Enumerable.Repeat(1f, 960).ToArray(); q.Read(dst); Assert(dst.All(x => x == 0)); Assert(q.Stats.Silence == 480); });
Check("bounded queue and old frames dropped", () => { var q = new AudioQueue(48000); q.Enqueue(new float[250000]); Assert(q.Stats.BufferedMs <= 1200.01 && q.Stats.Dropped > 0); });
Check("software gain and finite output", () => { var q = new AudioQueue(48000) { Gain = .5f }; q.Enqueue(Enumerable.Repeat(2f, 16000).ToArray()); float[] dst = new float[6000]; q.Read(dst); Assert(dst.All(x => float.IsFinite(x) && x >= 0 && x <= 1)); Assert(dst.Max() > .9); });
Check("mute", () => { var q = new AudioQueue(48000) { Gain = 0 }; q.Enqueue(Enumerable.Repeat(1f, 16000).ToArray()); float[] dst = new float[2000]; q.Read(dst); Assert(dst.All(x => x == 0)); });
Check("delay needs prefill", () => { var q = new AudioQueue(48000) { Gain = 1, DelayMs = 250 }; q.Enqueue(Enumerable.Repeat(.5f, 12000).ToArray()); float[] dst = new float[2000]; q.Read(dst); Assert(dst.All(x => x == 0)); q.Enqueue(Enumerable.Repeat(.5f, 35000).ToArray()); q.Read(dst); Assert(dst.Max() > .1); });
Check("delay changes flush old audio", () => { var q = new AudioQueue(48000); q.Enqueue(new float[10000]); q.DelayMs = 300; Assert(q.Stats.BufferedMs == 0); });
Check("reset flushes", () => { var q = new AudioQueue(48000); q.Enqueue(new float[10000]); q.Reset(); Assert(q.Stats.BufferedMs == 0); });
Check("case insensitive feedback guard", () => Reject(() => RoutingRules.Validate("A", "a", "A")));
Check("short peaks survive silence until consumed", () =>
{
    var q = new AudioQueue(48000) { Gain = 1 };
    float[] block = new float[9600];
    block[4800] = .8f;
    q.Enqueue(block);
    q.Read(block);
    q.Read(block);
    q.Enqueue(block);
    Assert(q.TakePeaks() == (.8f, .8f));
    Assert(q.TakePeaks() == (0f, 0f));
    q.Enqueue([1f, 1f]);
    q.DelayMs = 20;
    Assert(q.TakePeaks() == (0f, 0f));
});
foreach (var profile in BufferProfile.All)
{
    Check(profile.Name + " priming and independent meters", () =>
    {
        var q = new AudioQueue(48000, profile: profile) { Gain = 0 };
        float[] block = Enumerable.Repeat(.4f, 960).ToArray(), dst = new float[960];
        for (int i = 10; i < profile.PrefillMs; i += 10) { q.Enqueue(block); q.Read(dst); Assert(q.Stats.BufferedMs == i); }
        q.Enqueue(block); q.Read(dst);
        Assert(q.Stats.BufferedMs == profile.PrefillMs - 10 && q.InputPeak == .4f && q.Stats.Level == 0);
    });
    Check(profile.Name + " jitter, drift and saturation", () =>
    {
        foreach (int rate in new[] { 44100, 48000 })
        {
            var q = new AudioQueue(rate, profile: profile) { DelayMs = 500 };
            var block = new float[rate / 50];
            for (int i = 0; i < 2000; i++)
            {
                if (i % 10 != 0) q.Enqueue(block);
                if (i % 10 == 1) q.Enqueue(block);
                q.Read(block);
            }
            Assert(q.Stats.Dropped == 0 && q.Stats.Silence == (500 + profile.PrefillMs - 10) * rate / 1000);
            q.Enqueue(new float[rate * 4]); q.Read(block);
            Assert(q.Stats.BufferedMs <= 500 + profile.CeilingMs && q.Stats.Dropped > 0);
        }
    });
}
Check("adaptive recovery grows once, decays and ignores prolonged idle", () =>
{
    var q = new AudioQueue(8000, profile: BufferProfile.Low, adaptive: true);
    float[] block = new float[160];
    for (int i = 0; i < 20; i++) { q.Enqueue(block); q.Read(block); }
    for (int i = 0; i < 3; i++) q.Read(block);
    q.Enqueue(block); q.Read(block);
    Assert(q.Timing.TargetMs == 40 && q.Timing.Recoveries == 1);
    for (int i = 0; i < 6100; i++) { q.Enqueue(block); q.Read(block); }
    Assert(q.Timing.TargetMs == 30);
    for (int i = 0; i < 30; i++) q.Read(block);
    q.Enqueue(block); q.Read(block);
    Assert(q.Timing.Recoveries == 1);
});
Check("burst recovery uses increased target before reading", () =>
{
    var q = new AudioQueue(48000, profile: BufferProfile.Low, adaptive: true);
    float[] burst = Enumerable.Repeat(.4f, 2880).ToArray();
    var dst = new float[960];
    q.Enqueue(burst);
    for (int i = 0; i < 4; i++) q.Read(dst);
    q.Enqueue(burst);
    q.Read(dst);
    Assert(q.Timing.TargetMs == 40 && dst.All(v => v == 0) && q.Stats.BufferedMs == 30);
    q.Enqueue(burst.AsSpan(0, 960));
    q.Read(dst);
    Assert(dst[^1] > 0);
});
Check("clock correction stays stereo, finite and bounded at 44.1 kHz", () =>
{
    var q = new AudioQueue(44100, profile: BufferProfile.Balanced, adaptive: true) { Gain = 1 };
    var input = new float[882];
    var output = new float[882];
    for (int i = 0; i < input.Length; i += 2) { input[i] = MathF.Sin(i * .05f); input[i + 1] = -input[i]; }
    for (int n = 0; n < 2000; n++)
    {
        q.Enqueue(input);
        if (n == 80 || n == 81) q.Enqueue(input);
        q.Read(output);
        for (int i = 0; i < output.Length; i += 2)
            Assert(float.IsFinite(output[i]) && output[i] == -output[i + 1] && Math.Abs(output[i]) <= 1);
        Assert(Math.Abs(q.Timing.Ppm) <= 1000);
    }
    Assert(q.Stats.Dropped == 0 && q.Stats.BufferedMs < 48 && q.Timing.Ppm > 0);
});
Check("adaptive target has a ceiling and manual reset clears it", () =>
{
    var q = new AudioQueue(8000, profile: BufferProfile.Low, adaptive: true);
    var block = new float[160];
    for (int attempt = 0; attempt < 12; attempt++)
    {
        for (int i = 0; i < 12; i++) { q.Enqueue(block); q.Read(block); }
        for (int i = 0; i < 5; i++) q.Read(block);
        Assert(q.Timing.TargetMs <= 50);
    }
    Assert(q.Timing.TargetMs == 50);
    q.DelayMs = 123;
    Assert(q.Stats.BufferedMs == 0 && q.Timing.TargetMs == 30 && q.Timing.Ppm == 0);
});
foreach (int direction in new[] { -1, 1 })
    Check($"30 simulated minutes at {direction * 250} ppm", () =>
    {
        var q = new AudioQueue(8000, profile: BufferProfile.Low, adaptive: true) { Gain = 1, DelayMs = 20 };
        float[] src = new float[162], dst = new float[160];
        for (int i = 0; i < src.Length; i += 2) { src[i] = .2f; src[i + 1] = -.2f; }
        for (int i = 0; i < 180000; i++)
        {
            q.Enqueue(src.AsSpan(0, 160 + (i % 50 == 49 ? 2 * direction : 0)));
            q.Read(dst);
            if (i > 20) Assert(dst[0] > .19 && dst[1] < -.19);
        }
        Assert(q.Stats.Dropped == 0 && q.Timing.Recoveries == 0 && q.Stats.BufferedMs is > 25 and < 55);
        Assert(q.Timing.Ppm * direction is > 0 and <= 1000);
    });
Console.WriteLine($"{passed} checks passed.");




