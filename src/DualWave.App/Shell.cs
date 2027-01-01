using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DualWave.Core;
using Forms = System.Windows.Forms;

namespace DualWave.App;

public partial class MainWindow
{
    private sealed record Pair(string A, string B, string Label, string Profile, int Gain, int Delay, bool Muted, bool Adaptive = true);
    private sealed record Preferences(string Theme, bool Tray, Pair[] Pairs, string? LastA = null, string? LastB = null, string? LastProfile = null, Calibration[]? Calibrations = null, bool Reconnect = false, bool Hotkeys = false);
    private readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DualWave", "v3.json");
    private readonly List<Pair> pairs = [];
    private readonly Forms.NotifyIcon tray = new();
    private readonly Forms.ToolStripMenuItem toggle = new("Start sharing"), mute = new("Mute B");
    private BufferProfile Profile => Profiles.SelectedItem as BufferProfile ?? BufferProfile.Balanced;
    private int page;
    private void Setup()
    {
        Preferences? prefs = null;
        try
        {
            var file = File.Exists(settingsFile) ? settingsFile : Path.Combine(Path.GetDirectoryName(settingsFile)!, "v2.json");
            if (File.Exists(file)) prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        if (prefs?.Pairs is { } saved)
            pairs.AddRange(saved.Where(p => p is { A.Length: > 0, B.Length: > 0, Gain: >= 0 and <= 100, Delay: >= 0 and <= 500 }));
        if (prefs?.Calibrations is { } entries)
            calibrations.AddRange(entries.Where(c => c is { A.Length: > 0, B.Length: > 0, Delay: >= 0 and <= 500 }));
        ReconnectBox.IsChecked = prefs?.Reconnect == true;
        Saved.ItemsSource = pairs;
        Saved.SelectedIndex = 0;
        ToTray.IsChecked = prefs?.Tray == true;
        Profiles.ItemsSource = BufferProfile.All;
        Profiles.SelectedItem = BufferProfile.All.FirstOrDefault(p => p.Name == prefs?.LastProfile) ?? BufferProfile.Balanced;
        selectedA = prefs?.LastA;
        selectedB = prefs?.LastB;
        Themes.ItemsSource = new[] { "Dark", "Light", "System" };
        Themes.SelectedIndex = prefs?.Theme switch { "Dark" => 0, "Light" => 1, _ => 2 };
        ConnectWindows(prefs?.Hotkeys == true);
        ShowPage(0);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open DualWave", null, (_, _) => Restore());
        menu.Items.Add("Toggle mini-player", null, (_, _) => MiniClick(this, new()));
        menu.Items.Add(toggle);
        toggle.Click += (_, _) =>
        {
            if (StopBtn.IsEnabled) StopClicked(this, new());
            else if (StartBtn.IsEnabled) StartClicked(this, new());
        };
        var volume = new Forms.ToolStripMenuItem("Mirror volume");
        volume.DropDownItems.Add("Increase 5%", null, (_, _) => GainSlider.Value = Math.Min(100, GainSlider.Value + 5));
        volume.DropDownItems.Add("Decrease 5%", null, (_, _) => GainSlider.Value = Math.Max(0, GainSlider.Value - 5));
        menu.Opening += (_, _) => volume.Text = $"Mirror volume   {GainSlider.Value:0}%";
        menu.Items.Add(volume);
        menu.Items.Add(mute);
        mute.Click += (_, _) => MuteBox.IsChecked = MuteBox.IsChecked != true;
        menu.Items.Add("Exit", null, (_, _) => Close());
        tray.ContextMenuStrip = menu;
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.DoubleClick += (_, _) => Restore();
        tray.Visible = true;
        StateChanged += (_, _) =>
        {
            bool full = WindowState == WindowState.Maximized;
            Root.Margin = new Thickness(full ? 8 : 0);
            MaximizeBtn.Content = full ? "\uE923" : "\uE922";
            MaximizeBtn.ToolTip = full ? "Restore" : "Maximize";
            System.Windows.Automation.AutomationProperties.SetName(MaximizeBtn, (string)MaximizeBtn.ToolTip);
            if (WindowState == WindowState.Minimized && ToTray.IsChecked == true) Hide();
        };
    }
    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
            var prefs = new Preferences((string)Themes.SelectedItem, ToTray.IsChecked == true, pairs.ToArray(), selectedA, selectedB, Profile.Name, calibrations.ToArray(), ReconnectBox.IsChecked == true, GlobalKeys.IsChecked == true);
            File.WriteAllText(settingsFile + ".tmp", JsonSerializer.Serialize(prefs));
            File.Move(settingsFile + ".tmp", settingsFile, true);
        }
        catch (Exception ex) { StatusText.Text = "Settings could not be saved. " + ex.Message; }
    }
    private void SavePair(object sender, RoutedEventArgs e)
    {
        if (Source is not { } a || Dest is not { } b || a.Id == b.Id) { StatusText.Text = "Choose two distinct devices first."; return; }
        var label = PresetName.Text.Trim();
        if (label.Length == 0) label = $"{a.Name} + {b.Name}";
        var p = new Pair(a.Id, b.Id, $"{label}  ·  {Profile.Name}", Profile.Name, (int)GainSlider.Value, (int)DelaySlider.Value, MuteBox.IsChecked == true, Adaptive);
        pairs.RemoveAll(x => x.A == p.A && x.B == p.B && x.Profile == p.Profile);
        pairs.Add(p);
        PresetName.Clear();
        Saved.Items.Refresh();
        Saved.SelectedItem = p;
        StatusText.Text = "Device preset saved.";
        Persist();
    }
    private void RenamePair(object sender, RoutedEventArgs e)
    {
        if (Saved.SelectedItem is not Pair p || string.IsNullOrWhiteSpace(PresetName.Text))
        {
            StatusText.Text = "Select a saved preset and enter a new name.";
            return;
        }
        var renamed = p with { Label = $"{PresetName.Text.Trim()}  ·  {p.Profile}" };
        pairs[pairs.IndexOf(p)] = renamed;
        Saved.Items.Refresh();
        Saved.SelectedItem = renamed;
        PresetName.Clear();
        StatusText.Text = "Preset renamed.";
        Persist();
    }
    private void DeletePair(object sender, RoutedEventArgs e)
    {
        if (Saved.SelectedItem is not Pair p) { StatusText.Text = "Select a saved preset first."; return; }
        pairs.Remove(p);
        Saved.Items.Refresh();
        Saved.SelectedIndex = 0;
        StatusText.Text = "Preset removed.";
        Persist();
    }
    private void LoadPair(object sender, RoutedEventArgs e)
    {
        if (Saved.SelectedItem is not Pair p) { StatusText.Text = "Select a saved preset first."; return; }
        Refresh(p.A, p.B);
        if (Source?.Id != p.A || Dest?.Id != p.B) { StatusText.Text = "Preset device offline. Reconnect both devices and load again."; return; }
        Profiles.SelectedItem = BufferProfile.All.FirstOrDefault(x => x.Name == p.Profile) ?? BufferProfile.Balanced;
        GainSlider.Value = p.Gain;
        DelaySlider.Value = p.Delay;
        AdaptiveBox.IsChecked = p.Adaptive;
        MuteBox.IsChecked = p.Muted;
        ShowPage(0);
    }
    private void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void MinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void MaximizeClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void ResizeLayout(object sender, SizeChangedEventArgs e)
    {
        if (Cards == null || TimingCards == null) return;
        TimingCards.Columns = ActualWidth < 820 ? 1 : 2;
        foreach (FrameworkElement card in TimingCards.Children)
            card.Margin = TimingCards.Columns == 1 ? new Thickness(0, 0, 0, 12) :
                card == TimingCards.Children[0] ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0);
        Cards.Columns = ActualWidth < 790 ? 1 : 2;
        foreach (FrameworkElement card in Cards.Children)
            card.Margin = Cards.Columns == 1 ? new Thickness(0, 0, 0, 12) : card == Cards.Children[0] ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0);
    }
    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.D5)
            MiniClick(this, new());
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D4)
        {
            if (compact) MiniClick(this, new());
            ShowPage(e.Key - Key.D1);
        }
        else if (e.Key == Key.Escape && StopBtn.IsEnabled) StopClicked(this, new());
        else return;
        e.Handled = true;
    }
    private void Navigate(object sender, RoutedEventArgs e) => ShowPage(int.Parse((string)((Button)sender).Tag));
    private void ShowPage(int index)
    {
        page = index;
        StackPanel[] pages = [Home, SyncPage, HelpPage, SettingsPage];
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            var button = (Button)Nav.Children[i];
            button.Background = i == index ? (Brush)FindResource("TintA") : Brushes.Transparent;
            button.SetResourceReference(ForegroundProperty, i == index ? "A" : "Soft");
        }
        Scroll.ScrollToTop();
        if (SystemParameters.ClientAreaAnimation)
            pages[index].BeginAnimation(OpacityProperty, new DoubleAnimation(.6, 1, TimeSpan.FromMilliseconds(145)) { FillBehavior = FillBehavior.Stop });
    }
    private void ThemeChanged(object sender, SelectionChangedEventArgs e) => ApplyTheme();
    private void ApplyTheme()
    {
        bool dark = Themes.SelectedIndex == 2 ? WindowsDark() : Themes.SelectedIndex == 0;
#pragma warning disable WPF0001
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        void Set(string key, string night, string day) => Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : day));
        Set("Canvas", "#10131C", "#F2F5FB");
        Set("Panel", "#1A1F2C", "#FFFFFF");
        Set("Line", "#2C3345", "#DCE2EE");
        Set("Ink", "#F4F6FD", "#15203A");
        Set("Soft", "#B4BFD5", "#50607B");
        Set("Field", "#2C3549", "#E9EEF7");
        Set("A", "#84C9FF", "#105BB4");
        Set("B", "#C2A4FF", "#6F39C0");
        Set("TintA", "#203753", "#DDEDFE");
        Set("TintB", "#362A50", "#EEE5FF");
        ShowPage(page);
    }
    private void ResetDelay(object sender, RoutedEventArgs e) => DelaySlider.Value = 0;
    private void ProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        RecallCalibration();
        var p = Profile;
        ProfileBadge.Content = p.Name + "  ›";
        ProfileInfo.Text = $"Capture {p.CaptureMs} ms   ·   Render {p.RenderMs} ms\nPre-fill {p.PrefillMs} ms   ·   Queue ceiling +{p.CeilingMs} ms";
    }
}





