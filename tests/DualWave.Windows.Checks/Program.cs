using System.Diagnostics;
using DualWave.App;
using DualWave.Core;

var a = new Endpoint("a", "same label", true);
var b = new Endpoint("b", "same label", false);
if (!Devices.RouteAvailable([a, b], "a", "b") ||
    Devices.RouteAvailable([a], "a", "b") ||
    Devices.RouteAvailable([b], "a", "b") ||
    Devices.RouteAvailable([a with { IsDefault = false }, b with { IsDefault = true }], "a", "b") ||
    Devices.RouteAvailable([a, b], "a", "A"))
    throw new Exception("Endpoint validation failed.");
using (var invalid = new Mirror("a", "a"))
{
    try { invalid.Start(0, 0); throw new Exception("Feedback accepted."); }
    catch (InvalidOperationException) { }
    invalid.Dispose();
}
Console.WriteLine("PASS disconnect A/B, default switch, duplicate ID, failed start and repeated dispose");
using (var cancelled = new Mirror("a", "b"))
{
    try { cancelled.Start(0, 0, token: new CancellationToken(true)); throw new Exception("Started despite cancellation"); }
    catch (OperationCanceledException) { Console.WriteLine("PASS startup cancellation"); }
}
var ticket = new Recovery("a", "b", 100);
if (ticket.Check([a], 0) != RecoveryStep.Wait ||
    ticket.Check([b], 0) != RecoveryStep.Wait ||
    ticket.Check([a, b with { Id = "other" }], 0) != RecoveryStep.Wait ||
    ticket.Check([a with { IsDefault = false }, b], 0) != RecoveryStep.Cancel ||
    ticket.Check([a, b], 100) != RecoveryStep.Cancel ||
    ticket.Check([a, b], 99) != RecoveryStep.Resume)
    throw new Exception("Wrong reconnect decision");
Console.WriteLine("PASS reconnect only the same pair before expiry with A still default");
if (args.Length == 1 && args[0] == "--battery")
{
    var outputs = Devices.List();
    var levels = BluetoothBattery.Read(outputs.Select(d => d.Id));
    foreach (var endpoint in outputs)
        Console.WriteLine(endpoint.Name + (levels.TryGetValue(endpoint.Id, out int charge) ? $" {charge}%" : " unavailable"));
    return;
}
if (args.Length == 0) { await InstallCheck.Run(); return; }
if (args.Length != 2 && args.Length != 3) throw new ArgumentException("Pass exact A and B output names to test playback.");
var devices = Devices.List();
string source = devices.Single(d => d.Name == args[0] && d.IsDefault).Id;
string dest = devices.Single(d => d.Name == args[1]).Id;
if (args.Length == 3)
{
    if (args[2].StartsWith("--observe=")) { await ReleaseCheck.Run(source,dest,int.Parse(args[2][10..])); return; }
    if (args[2] is "--monitor" or "--monitor-low")
    {
        await Soak.Monitor(source, dest, args[2] == "--monitor-low");
        return;
    }
    if (args[2] is not ("--soak" or "--long")) throw new ArgumentException("Expected --soak");
    await Soak.Run(source, dest, args[2] == "--long");
    return;
}
foreach (var profile in BufferProfile.All)
{
    using var engine = new Mirror(source, dest);
    engine.Start(.5f, 0, profile);
    var queue = engine.Queue!;
    var tone = Probe.PlayAsync([source], CancellationToken.None);
    var watch = Stopwatch.StartNew();
    var samples = new List<(double cap, double render, double queue, long silence, float peak, long dropped)>();
    while (watch.ElapsedMilliseconds < 2900)
    {
        await Task.Delay(13);
        if (engine.StartupFailure is { } error) throw new Exception(error);
        if (watch.ElapsedMilliseconds < 600) continue;
        var padding = engine.Padding;
        var stats = queue.Stats;
        samples.Add((padding.CaptureMs, padding.RenderMs, stats.BufferedMs, stats.Silence, stats.Level, stats.Dropped));
    }
    await tone;
    var silence = samples.Last().silence - samples.First().silence;
    Console.WriteLine($"{profile} {queue.SampleRate} Hz, n={samples.Count}, mean ms: capture {samples.Average(x => x.cap):F2}, render {samples.Average(x => x.render):F2}, queue {samples.Average(x => x.queue):F2}, drops {queue.Stats.Dropped}, after warmup drops {samples.Last().dropped - samples.First().dropped}, new silence frames {silence}");
    if (samples.All(x => x.peak == 0) || !Devices.RouteAvailable(Devices.List(), source, dest))
        throw new Exception("No mirror signal or route changed.");
    engine.Dispose();
    if (queue.Stats.BufferedMs != 0) throw new Exception("Stale queue after stop.");
}








