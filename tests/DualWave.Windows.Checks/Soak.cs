using DualWave.App;
using DualWave.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Diagnostics;

internal static class Soak
{
    // Keep A's mixer active with zeros. No captured samples are sent to A.
    private sealed class Silence(int rate) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
        public int Read(Span<byte> buffer) { buffer.Clear(); return buffer.Length; }
    }

    // Compare pacing with a silent B stream. A must already be playing.
    public static async Task Monitor(string a, string b, bool low)
    {
        using var mirror = new Mirror(a, b);
        mirror.Start(0, 0, low ? BufferProfile.Low : BufferProfile.Balanced);
        var queue = mirror.Queue!;
        await Task.Delay(1000);
        var start = queue.Stats;
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < (low ? 720 : 180))
        {
            var now = sw.ElapsedMilliseconds;
            double min = 1000, max = 0, sum = 0;
            int n = 0;
            do
            {
                await Task.Delay(23);
                var ms = queue.Stats.BufferedMs;
                min = Math.Min(min, ms);
                max = Math.Max(max, ms);
                sum += ms;
                n++;
            } while (sw.ElapsedMilliseconds - now < 1000);
            if (mirror.StartupFailure != null || !Devices.RouteAvailable(Devices.List(), a, b))
                throw new Exception(mirror.StartupFailure ?? "Output changed");
            var s = queue.Stats;
            var t = queue.Timing;
            Console.WriteLine($"{sw.Elapsed.TotalSeconds:F0}s range {min:F1}-{max:F1} avg {sum / n:F1} target {t.TargetMs} ppm {t.Ppm} events {t.Recoveries} dropped {s.Dropped - start.Dropped} silence {s.Silence - start.Silence}");
        }
    }

    public static async Task Run(string a, string b, bool extended)
    {
        using var catalog = new MMDeviceEnumerator();
        using var device = catalog.GetDevice(a);
        using var source = new WasapiPlayerBuilder().WithDevice(device).WithSharedMode().WithLatency(100).Build();
        source.Init(new Silence(Devices.Rate(device)));
        source.Play();
        for (int i = 0; i < 20; i++)
        {
            using var mirror = new Mirror(a, b);
            mirror.Start(.5f, 0);
            await Task.Delay(200);
            if (mirror.StartupFailure != null) throw new Exception(mirror.StartupFailure);
            mirror.Dispose();
            if (mirror.Queue!.Stats.BufferedMs != 0) throw new Exception("Stale frames");
        }
        Console.WriteLine("PASS 20 hardware start/stop cycles");
        int seconds = extended ? 1800 : 60;
        foreach (var profile in extended ? new[] { BufferProfile.Low } : new[] { BufferProfile.Low, BufferProfile.Balanced })
        {
            using var mirror = new Mirror(a, b);
            mirror.Start(.5f, 0, profile);
            await Task.Delay(1000);
            var q = mirror.Queue!;
            var start = q.Stats;
            var clock = Stopwatch.StartNew();
            int n = 0;
            double sum = 0, max = 0;
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                await Task.Delay(97);
                if (++n % 10 == 0 && !Devices.RouteAvailable(Devices.List(), a, b)) throw new Exception("Output changed");
                if (mirror.StartupFailure != null) throw new Exception(mirror.StartupFailure);
                if (n % 600 == 0) Console.WriteLine($"{clock.Elapsed.TotalSeconds:F0}s {q.Timing} dropped {q.Stats.Dropped - start.Dropped} silence {q.Stats.Silence - start.Silence}");
                var value = q.Stats.BufferedMs;
                sum += value;
                max = Math.Max(max, value);
            }
            var end = q.Stats;
            Console.WriteLine($"{profile} {seconds} s mixer, mean {sum / n:F1} ms, peak {max:F1} ms, dropped {end.Dropped - start.Dropped}, silence {end.Silence - start.Silence} frames");
            if (max == 0 || max > profile.CeilingMs + profile.CaptureMs) throw new Exception("Check queue activity");
        }
    }
}



