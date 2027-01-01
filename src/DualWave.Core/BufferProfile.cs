namespace DualWave.Core;

public sealed record BufferProfile
{
    public string Name { get; }
    public int CaptureMs { get; }
    public int RenderMs { get; }
    public int PrefillMs { get; }
    public int CeilingMs { get; }

    private BufferProfile(string name, int capture, int render, int prefill, int ceiling)
        => (Name, CaptureMs, RenderMs, PrefillMs, CeilingMs) = (name, capture, render, prefill, ceiling);

    public static BufferProfile Low { get; } = new("Low Latency", 30, 30, 30, 70);
    public static BufferProfile Balanced { get; } = new("Balanced", 30, 50, 40, 100);
    public static BufferProfile Stable { get; } = new("Stable", 50, 100, 100, 200);
    public static IReadOnlyList<BufferProfile> All { get; } = [Low, Balanced, Stable];
    public override string ToString() => Name;
}


