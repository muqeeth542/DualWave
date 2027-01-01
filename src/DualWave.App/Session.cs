using DualWave.Core;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace DualWave.App;

public partial class MainWindow
{
    private Recovery? recovery;
    private long lastAutomaticStart;
    private long nextBattery;
    private int batteryVersion;
    private readonly List<Calibration> calibrations = [];
    private sealed record Calibration(string A, string B, string Profile, int Delay, bool Adaptive);
    private bool Adaptive => AdaptiveBox.IsChecked == true;

    private static string ShortName(Endpoint? endpoint, string fallback)
    {
        var name = endpoint?.Name ?? fallback;
        int open = name.IndexOf('(');
        return open > 0 && name.EndsWith(')') ? name[(open + 1)..^1] : name;
    }

    private bool Matches(Calibration c) => c.A == Source?.Id && c.B == Dest?.Id && c.Profile == Profile.Name;

    private void RecallCalibration()
    {
        if (!initialized || mirror != null || busy || recovery != null) return;
        var saved = calibrations.LastOrDefault(Matches);
        DelaySlider.Value = saved?.Delay ?? 0;
        AdaptiveBox.IsChecked = saved?.Adaptive ?? true;
        CalibrationLabel.Text = saved == null ? "No saved timing for this pair and profile." :
            $"Saved for this pair   ·   {saved.Delay} ms on B   ·   {(saved.Adaptive ? "Adaptive" : "Fixed")}";
    }

    private void SaveTiming(object sender, RoutedEventArgs e)
    {
        if (Source is not { } a || Dest is not { } b || a.Id == b.Id) return;
        calibrations.RemoveAll(Matches);
        calibrations.Add(new Calibration(a.Id, b.Id, Profile.Name, (int)DelaySlider.Value, Adaptive));
        CalibrationLabel.Text = $"Saved for this pair   ·   {DelaySlider.Value:0} ms on B   ·   {(Adaptive ? "Adaptive" : "Fixed")}";
        Persist();
    }

    private void Nudge(object sender, RoutedEventArgs e) =>
        DelaySlider.Value = Math.Clamp(DelaySlider.Value + int.Parse((string)((Button)sender).Tag), 0, 500);

    private void Announce(string title, string message)
    {
        StatusText.Text = message;
        if (!closing && (!IsVisible || WindowState == WindowState.Minimized))
            tray.ShowBalloonTip(4000, title, message, Forms.ToolTipIcon.Info);
    }

    private async Task Lost(Mirror active, string reason, bool allowRecovery)
    {
        if (mirror != active || closing || busy) return;
        if (allowRecovery && ReconnectBox.IsChecked == true && (lastAutomaticStart == 0 || Environment.TickCount64 - lastAutomaticStart >= 30000))
            recovery = new Recovery(active.SourceId, active.DestinationId, Environment.TickCount64 + 120000);
        await Stop(reason);
        if (closing) return;
        Refresh();
        if (recovery != null)
        {
            Announce("Sharing paused", "Waiting up to 2 minutes for the same outputs. Stop cancels reconnection.");
            SourceState.Text = Source == null ? "Offline" : "Paused";
            DestState.Text = Dest == null ? "Offline" : "Paused";
        }
        else Announce("Sharing stopped", reason);
    }

    private void CancelRecovery(string message)
    {
        recovery = null;
        Refresh();
        Announce("Sharing stopped", message);
    }

    private void CheckRecovery(List<Endpoint> list, Recovery ticket)
    {
        switch (ticket.Check(list, Environment.TickCount64))
        {
            case RecoveryStep.Cancel:
                CancelRecovery("Reconnection expired or the default changed. Review both devices.");
                return;
            case RecoveryStep.Wait:
                if (list.Any(d => d.Id == ticket.A)) SourceState.Text = "Paused";
                else SourceState.Text = "Offline";
                DestState.Text = list.Any(d => d.Id == ticket.B) ? "Paused" : "Offline";
                return;
            case RecoveryStep.Resume:
                Refresh(ticket.A, ticket.B);
                recovery = null;
                Controls();
                if (Source?.Id == ticket.A && Dest?.Id == ticket.B && StartBtn.IsEnabled)
                {
                    lastAutomaticStart = Environment.TickCount64;
                    StartClicked(this, new RoutedEventArgs());
                }
                else Announce("Check outputs", "The outputs changed again. Confirm both selections.");
                return;
        }
    }

    private async void ReadBatteries()
    {
        var a = Source?.Id;
        var b = Dest?.Id;
        var version = ++batteryVersion;
        nextBattery = Environment.TickCount64 + 60000;
        try
        {
            var ids = new[] { a, b }.OfType<string>().ToArray();
            var levels = await Task.Run(() => BluetoothBattery.Read(ids));
            if (closing || version != batteryVersion || a != Source?.Id || b != Dest?.Id) return;
            SourceCharge.Text = a != null && levels.TryGetValue(a, out int left) ? $"  Battery {left}%" : "";
            DestCharge.Text = b != null && levels.TryGetValue(b, out int right) ? $"  Battery {right}%" : "";
        }
        catch
        {
            if (version == batteryVersion) SourceCharge.Text = DestCharge.Text = "";
        }
    }
}


