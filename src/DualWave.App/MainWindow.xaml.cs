using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DualWave.Core;

namespace DualWave.App;

public partial class MainWindow : Window
{
    private Mirror? mirror;
    private CancellationTokenSource? probe, opening, pulse;
    private Task? pulseTask;
    private bool busy, initialized, closing, allowClose;
    private int ticks;
    private bool stopRequested;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    public MainWindow() { InitializeComponent(); timer.Tick += Tick; }
    private Endpoint? Source => SourceBox.SelectedItem as Endpoint;
    private Endpoint? Dest => DestBox.SelectedItem as Endpoint;
    private float Gain => MuteBox.IsChecked == true ? 0 : (float)(GainSlider.Value / 100);
    private void WindowLoaded(object sender, RoutedEventArgs e) { Setup(); initialized = true; Refresh(); timer.Start(); }
    private bool updating, checking, hasReviewed;
    private string? selectedA, selectedB;
    private void Refresh(string? requestedA = null, string? requestedB = null)
    {
        if (busy || mirror != null || probe != null) return;
        updating = true;
        try
        {
            var endpoints = Devices.List();
            var priorA = Source?.Id;
            var priorB = Dest?.Id;
            selectedA = requestedA ?? selectedA ?? endpoints.FirstOrDefault(x => x.IsDefault)?.Id;
            selectedB = requestedB ?? selectedB ?? endpoints.FirstOrDefault(x => x.Id != selectedA)?.Id;
            SourceBox.ItemsSource = endpoints;
            DestBox.ItemsSource = endpoints;
            SourceBox.SelectedItem = endpoints.FirstOrDefault(x => x.Id == selectedA);
            DestBox.SelectedItem = endpoints.FirstOrDefault(x => x.Id == selectedB);
            if (priorA != Source?.Id || priorB != Dest?.Id || !hasReviewed || requestedA != null)
                RecallCalibration();
            hasReviewed = true;
        }
        catch (Exception ex)
        {
            SourceBox.ItemsSource = DestBox.ItemsSource = null;
            StatusText.Text = "Could not enumerate outputs. " + ex.Message;
            Controls();
            return;
        }
        finally { updating = false; }
        Review();
    }
    private void Review()
    {
        Controls();
        ReadPrimary();
        SourceCharge.Text = DestCharge.Text = "";
        ReadBatteries();
        try
        {
            RoutingRules.Validate(Source?.Id, Dest?.Id, Source?.IsDefault == true ? Source.Id : null);
            StatusText.Text = "Ready to share. Test both at a comfortable volume.";
        }
        catch (Exception ex) { StatusText.Text = ex.Message + " Refresh after connecting."; }
    }
    private void ReadPrimary()
    {
        updating = true;
        try
        {
            if (Source is not { } source)
            {
                PrimarySlider.IsEnabled = PrimaryMute.IsEnabled = false;
                PrimaryText.Text = "—";
                return;
            }
            using var catalog = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            using var d = catalog.GetDevice(source.Id);
            var volume = d.AudioEndpointVolume;
            PrimarySlider.Value = Math.Round(volume.MasterVolumeLevelScalar * 100);
            PrimaryText.Text = $"{PrimarySlider.Value:0}%";
            PrimaryMute.IsChecked = volume.Mute;
            PrimarySlider.IsEnabled = PrimaryMute.IsEnabled = true;
        }
        catch { PrimarySlider.IsEnabled = PrimaryMute.IsEnabled = false; PrimaryText.Text = "Unavailable"; }
        finally { updating = false; }
    }
    private void WritePrimary(bool muteOnly)
    {
        if (!initialized || updating || Source is not { } source) return;
        try
        {
            using var catalog = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            using var d = catalog.GetDevice(source.Id);
            if (muteOnly) d.AudioEndpointVolume.Mute = PrimaryMute.IsChecked == true;
            else
            {
                d.AudioEndpointVolume.MasterVolumeLevelScalar = (float)(PrimarySlider.Value / 100);
                PrimaryText.Text = $"{PrimarySlider.Value:0}%";
            }
        }
        catch (Exception ex) { ReadPrimary(); StatusText.Text = "Windows volume unavailable. " + ex.Message; }
    }
    private void PrimaryChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => WritePrimary(false);
    private void PrimaryMuteClick(object sender, RoutedEventArgs e) => WritePrimary(true);
    private void Controls()
    {
        if (!initialized) return;
        bool idle = recovery == null && !busy && mirror == null && probe == null && !closing;
        bool pair = Source != null && Dest != null && !string.Equals(Source.Id, Dest.Id, StringComparison.OrdinalIgnoreCase);
        SourceBox.IsEnabled = DestBox.IsEnabled = RefreshBtn.IsEnabled = Profiles.IsEnabled = PresetPanel.IsEnabled = idle;
        AdaptiveBox.IsEnabled = ReconnectBox.IsEnabled = idle;
        SaveTimingBtn.IsEnabled = pair && (idle || mirror != null);
        TestABtn.IsEnabled = idle && Source != null;
        TestBBtn.IsEnabled = idle && Dest != null;
        TestBothBtn.Content = mirror == null ? "_Test both" : "_Test mirror";
        TestBothBtn.ToolTip = mirror == null ? "Play quiet pulses directly on both devices" : "Play quiet pulses on A and listen for the mirrored copy on B";
        TestBothBtn.IsEnabled = (idle && pair) || (mirror != null && pulse == null && !closing);
        StartBtn.IsEnabled = idle && pair && Source!.IsDefault;
        StopBtn.IsEnabled = !idle && !closing;
        StopBtn.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        StartBtn.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        SourceState.Text = Source == null ? "Offline" : Source.IsDefault ? "Windows default" : "Not default";
        DestState.Text = Dest == null ? "Offline" : mirror == null ? "Connected" : "Mirroring";
        Live.Text = mirror != null ? "●  Capturing" : probe != null ? "Testing" : busy ? "Changing stream" : recovery != null ? "Reconnecting" : "Idle";
        tray.Text = "DualWave · " + Live.Text;
        toggle.Text = idle ? "Start sharing" : "Stop";
        toggle.Enabled = StartBtn.IsEnabled || StopBtn.IsEnabled;
        mute.Checked = MuteBox.IsChecked == true;
        MiniAction.Content = idle ? "_Start" : "_Stop";
        MiniAction.Background = idle ? System.Windows.Media.Brushes.RoyalBlue : System.Windows.Media.Brushes.Crimson;
        MiniAction.IsEnabled = idle ? StartBtn.IsEnabled : StopBtn.IsEnabled;
        MiniRoute.Text = ShortName(Source, "Choose A") + "  →  " + ShortName(Dest, "Choose B");
        if (mirror == null) QueueSummary.Text = recovery == null ? "Queue idle" : "Waiting for devices";
        timer.Interval = TimeSpan.FromMilliseconds(idle ? 500 : 100);
        LineA.Opacity = LineB.Opacity = mirror == null ? .45 : 1;
    }
    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || updating) return;
        selectedA = Source?.Id;
        selectedB = Dest?.Id;
        RecallCalibration();
        Review();
    }
    private void RefreshClicked(object sender, RoutedEventArgs e) => Refresh();
    private void BluetoothClicked(object sender, RoutedEventArgs e) => Open("ms-settings:bluetooth");
    private void SoundClicked(object sender, RoutedEventArgs e) => Open("ms-settings:sound");
    private void Open(string uri) { try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch (Exception ex) { StatusText.Text = ex.Message; } }
    private void GainChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!initialized) return; GainText.Text = $"{GainSlider.Value:0}%"; if (mirror?.Queue is { } q) q.Gain = Gain; }
    private void MuteChanged(object sender, RoutedEventArgs e) { if (!initialized) return; mute.Checked = MuteBox.IsChecked == true; if (mirror?.Queue is { } q) q.Gain = Gain; }
    private void DelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!initialized) return; DelayText.Text = $"{DelaySlider.Value:0} ms"; if (mirror?.Queue is { } q) q.DelayMs = (int)DelaySlider.Value; }
    private async void TestA(object sender, RoutedEventArgs e) { if (Source is { } s) await Test([s.Id]); }
    private async void TestB(object sender, RoutedEventArgs e) { if (Dest is { } d) await Test([d.Id]); }
    private async void TestBoth(object sender, RoutedEventArgs e)
    {
        if (mirror is not { } active)
        {
            if (Source is { } s && Dest is { } d) await Test([s.Id, d.Id]);
            return;
        }
        if (pulse != null || closing || busy) return;
        if (Gain == 0 || PrimaryMute.IsChecked == true)
        {
            StatusText.Text = "Check both volume and mute controls before testing the mirror.";
            return;
        }
        using var cts = new CancellationTokenSource();
        pulse = cts;
        Controls();
        StatusText.Text = "Listen for the same pulse on A and its mirrored copy on B.";
        try
        {
            pulseTask = Task.Run(async () =>
            {
                RoutingRules.Validate(active.SourceId, active.DestinationId, Devices.DefaultId());
                await Probe.PlayAsync([active.SourceId], cts.Token);
            });
            await pulseTask;
            if (mirror == active) StatusText.Text = "Sharing continues. If B sounds late, keep added delay at zero.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (mirror == active) StatusText.Text = "Mirror test failed. " + ex.Message; }
        finally
        {
            pulseTask = null;
            pulse = null;
            if (!closing) Controls();
        }
    }
    private async Task Test(string[] ids)
    {
        if (busy || mirror != null || probe != null) return;
        var cts = new CancellationTokenSource(); probe = cts; Controls();
        StatusText.Text = "Playing a quiet test signal. Listen to the selected output(s)…";
        MetricsText.Text = "No loopback during direct device tests.";
        try
        {
            await Task.Run(() => Probe.PlayAsync(ids, cts.Token));
            StatusText.Text = ids.Length == 2 ? "Test completed. Did you hear pulses in BOTH devices? Start sharing to test the mirrored path." : "Test completed. Confirm you heard the tone.";
        }
        catch (OperationCanceledException) { StatusText.Text = "Test stopped."; }
        catch (Exception ex) { StatusText.Text = "Test failed: " + ex.Message; }
        finally { MetricsText.Text = "Start sharing to see software timing."; probe = null; cts.Dispose(); Controls(); if (closing) FinishClose(); }
    }
    private void MiniActionClick(object sender, RoutedEventArgs e)
    {
        if (StopBtn.IsEnabled) StopClicked(sender, e);
        else if (StartBtn.IsEnabled) StartClicked(sender, e);
    }
    private async void StartClicked(object sender, RoutedEventArgs e)
    {
        if (recovery != null || busy || mirror != null || probe != null) return;
        string? a = Source?.Id, b = Dest?.Id;
        try { RoutingRules.Validate(a, b, Devices.DefaultId()); }
        catch (Exception ex) { StatusText.Text = ex.Message; return; }
        using var cts = new CancellationTokenSource();
        opening = cts;
        var m = new Mirror(a!, b!); busy = true; stopRequested = false; Controls();
        m.Failed += message => Dispatcher.BeginInvoke(new Action(async () => { if (ReferenceEquals(mirror, m)) await Lost(m, "Audio stream stopped. " + message, true); }));
        StatusText.Text = "Opening system-audio capture and secondary playback…";
        var profile = Profile; bool adaptive = Adaptive; float g = Gain; int delay = (int)DelaySlider.Value;
        try
        {
            await Task.Run(() => m.Start(g, delay, profile, cts.Token, adaptive));
            mirror = m;
            if (m.StartupFailure is { } error) throw new InvalidOperationException(error);
            if (m.Queue is { } q) { q.Gain = Gain; q.DelayMs = (int)DelaySlider.Value; }
            Announce("DualWave is capturing", "Sharing audio. Use Test mirror to compare A and B.");

            ticks = 0;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            await Task.Run(m.Dispose);
            StatusText.Text = "Start cancelled.";
        }
        catch (Exception ex) { mirror = null; await Task.Run(m.Dispose); Announce("Could not start", "Could not start. " + ex.Message); }
        finally { opening = null; busy = false; Controls(); if (closing || stopRequested) { if (mirror != null) await Stop("Stopped."); if (closing) FinishClose(); } }
    }
    private async void StopClicked(object sender, RoutedEventArgs e)
    {
        if (recovery != null) { CancelRecovery("Automatic reconnection cancelled."); return; }
        if (probe != null) { probe.Cancel(); return; }
        if (busy) { opening?.Cancel(); stopRequested = true; return; }
        await Stop("Stopped. Windows primary audio continues.");
    }
    private async Task Stop(string message)
    {
        if (mirror is not { } m || busy) return;
        mirror = null; busy = true; Controls(); StatusText.Text = "Stopping audio capture…";
        pulse?.Cancel();
        var pending = pulseTask;
        try
        {
            await Task.Run(m.Dispose);
            // Observe completion before closing the dispatcher. TestBoth handles any error.
            if (pending != null) await pending.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        }
        finally
        {
            busy = false; StatusText.Text = message; StreamState.Text = "Idle";
            AdviceText.Text = "Bluetooth timing varies. DualWave cannot advance B or delay A.";
            TimingText.Text = ""; MetricsText.Text = "Not capturing • Audio stays on this computer"; InputMeter.Value = Meter.Value = 0; Controls(); if (closing) FinishClose();
        }
    }
    private static double MeterValue(float peak, double previous)
    {
        // -60 dBFS to full scale, with a short visual release.
        var db = 20 * Math.Log10(Math.Clamp(peak, .001f, 1f));
        return Math.Max(previous - 22, (db + 60) * 100 / 60);
    }
    private async void Tick(object? sender, EventArgs e)
    {
        if (busy || closing) return;
        ticks++;
        if (IsVisible && WindowState != WindowState.Minimized && Environment.TickCount64 >= nextBattery) ReadBatteries();
        var ticket = recovery;
        var m = mirror;
        if (m?.Queue is { } hidden && ((page != 0 && !compact) || !IsVisible || WindowState == WindowState.Minimized))
            hidden.TakePeaks();
        if (m?.Queue is { } q && IsVisible && WindowState != WindowState.Minimized)
        {
            var stats = q.Stats;
            if (page == 0 || compact)
            {
                if (ticks % 3 == 0)
                {
                    var summary = $"Queue  {stats.BufferedMs:0} ms    ·    {(Adaptive ? "Adaptive" : "Fixed")}";
                    if (QueueSummary.Text != summary) QueueSummary.Text = summary;
                }
                var peaks = q.TakePeaks();
                InputMeter.Value = MeterValue(peaks.Input, InputMeter.Value);
                Meter.Value = MeterValue(peaks.Output, Meter.Value);
                if (!compact && SystemParameters.ClientAreaAnimation && peaks.Input > .001f && ticks % 2 == 0)
                    LineA.StrokeDashOffset = LineB.StrokeDashOffset = -((ticks / 2) % 7);
            }
            if (!compact && ticks % 3 == 0 && page == 1)
            {
                try
                {
                    var p = m.Padding;
                    var timing = q.Timing;
                    StreamState.Text = Adaptive ? "Adaptive" : "Fixed";
                    AdviceText.Text = (stats.Dropped > 0 || timing.Recoveries >= 2) ?
                        (Profile == BufferProfile.Stable ? "If gaps continue, reconnect both devices or check for headset calls." :
                        "If you hear gaps during playback, stop and try " + (Profile == BufferProfile.Low ? "Balanced." : "Stable.")) :
                        "Bluetooth timing varies. DualWave cannot advance B or delay A.";
                    TimingText.Text = $"Target {timing.TargetMs} ms + delay   ·   Rate {timing.Ppm:+0;-0;0} ppm   ·   Recoveries {timing.Recoveries}";
                    MetricsText.Text = $"{q.SampleRate:N0} Hz stereo float   ·   Capture {p.CaptureMs:0} ms   ·   Queue {stats.BufferedMs:0} ms   ·   Render {p.RenderMs:0} ms\nDropped {stats.Dropped:N0} frames   ·   Silence including pauses and startup {stats.Silence:N0} frames";
                }
                catch (Exception ex) { await Lost(m, "Timing unavailable. " + ex.Message, true); return; }
            }
        }
        if (checking || probe != null || ticks % (ticket != null ? 10 : m == null ? 6 : 10) != 0) return;
        checking = true;
        try
        {
            var list = await Task.Run(Devices.List);
            if (!ReferenceEquals(mirror, m) || busy || closing || probe != null || ticket != recovery) return;
            if (ticket != null) { CheckRecovery(list, ticket); return; }
            if (m != null && (!Devices.RouteAvailable(list, m.SourceId, m.DestinationId)))
            {
                bool switched = list.Any(d => d.Id == m.SourceId && !d.IsDefault);
                await Lost(m, switched ? "Windows default changed. Confirm A before restarting." :
                    "A device disconnected. Reconnect both outputs to restart.", !switched);
            }
            else if (m == null && (SourceBox.ItemsSource is not List<Endpoint> old || !list.SequenceEqual(old))) Refresh();
            else if (page == 0 && IsVisible && WindowState != WindowState.Minimized &&
                     !PrimarySlider.IsMouseCaptureWithin && !PrimarySlider.IsKeyboardFocusWithin) ReadPrimary();
        }
        catch (Exception ex)
        {
            if (ticket != null && recovery == ticket) CancelRecovery("Output check failed. Review the pair.");
            else if (m != null && ReferenceEquals(mirror, m)) await Stop("Device check failed. " + ex.Message);
        }
        finally { checking = false; }
    }
    private async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true; closing = true; timer.Stop(); opening?.Cancel();
        if (probe != null) { probe.Cancel(); return; }
        if (busy) return;
        if (mirror != null) await Stop("Stopped.");
        FinishClose();
    }
    private void FinishClose() { if (allowClose) return; allowClose = true; DisconnectWindows(); Persist(); tray.Visible = false; tray.ContextMenuStrip?.Dispose(); tray.Dispose(); Dispatcher.BeginInvoke(new Action(Close)); }
}









