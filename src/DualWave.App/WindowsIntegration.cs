using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace DualWave.App;

public partial class MainWindow
{
    private const int ToggleKey = 0x1301, MuteKey = 0x1302, MiniKey = 0x1303;
    private const uint CtrlAltShiftNoRepeat = 0x4007;
    private bool compact, wasMaximized;
    private Rect previousBounds;
    private HwndSource? messageSource;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private void ConnectWindows(bool hotkeys)
    {
        messageSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        messageSource?.AddHook(WindowMessage);
        GlobalKeys.IsChecked = hotkeys;
        if (hotkeys) SetHotkeys();
        StartupBox.IsChecked = LocalInstall.StartupEnabled;
        InstallBtn.IsEnabled = LocalInstall.CanInstall;
        if (!InstallBtn.IsEnabled)
            InstallBtn.Content = LocalInstall.IsInstalled ? "Installed" : "Portable EXE required";
    }

    private void DisconnectWindows()
    {
        UnregisterKeys();
        messageSource?.RemoveHook(WindowMessage);
    }

    private static bool WindowsDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch { return false; }
    }

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (closing) return IntPtr.Zero;
        if (message == 0x001A && Themes.SelectedIndex == 2)
            Dispatcher.BeginInvoke(new Action(ApplyTheme));
        if (message != 0x0312 || GlobalKeys.IsChecked != true) return IntPtr.Zero;
        switch ((int)wParam)
        {
            case ToggleKey:
                if (StopBtn.IsEnabled) StopClicked(this, new());
                else if (StartBtn.IsEnabled) StartClicked(this, new());
                else Restore();
                break;
            case MuteKey: MuteBox.IsChecked = MuteBox.IsChecked != true; break;
            case MiniKey: MiniClick(this, new()); break;
            default: return IntPtr.Zero;
        }
        handled = true;
        return IntPtr.Zero;
    }

    private void UnregisterKeys()
    {
        if (messageSource == null) return;
        foreach (var id in new[] { ToggleKey, MuteKey, MiniKey }) UnregisterHotKey(messageSource.Handle, id);
    }

    private void HotkeyClick(object sender, RoutedEventArgs e) => SetHotkeys();
    private void SetHotkeys()
    {
        if (messageSource == null) return;
        UnregisterKeys();
        if (GlobalKeys.IsChecked != true) { HotkeyHelp.Text = "Shortcuts are off."; return; }
        var handle = messageSource.Handle;
        if (!RegisterHotKey(handle, ToggleKey, CtrlAltShiftNoRepeat, 'S') ||
            !RegisterHotKey(handle, MuteKey, CtrlAltShiftNoRepeat, 'M') ||
            !RegisterHotKey(handle, MiniKey, CtrlAltShiftNoRepeat, 'D'))
        {
            UnregisterKeys();
            GlobalKeys.IsChecked = false;
            HotkeyHelp.Text = "A shortcut is already in use. Global shortcuts remain off.";
            return;
        }
        HotkeyHelp.Text = "Global shortcuts are active while DualWave is running.";
    }

    private void MiniClick(object sender, RoutedEventArgs e)
    {
        if (!IsVisible || WindowState == WindowState.Minimized) Restore();
        compact = !compact;
        if (compact)
        {
            wasMaximized = WindowState == WindowState.Maximized;
            if (wasMaximized) WindowState = WindowState.Normal;
            previousBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
            ResizeMode = ResizeMode.CanMinimize;
            MinWidth = 438;
            MinHeight = 226;
            Width = MinWidth;
            Height = MinHeight;
            Topmost = true;
        }
        else
        {
            Topmost = false;
            ResizeMode = ResizeMode.CanResize;
            MinWidth = 520;
            MinHeight = 440;
            Width = previousBounds.Width;
            Height = previousBounds.Height;
            Left = previousBounds.Left;
            Top = previousBounds.Top;
            if (wasMaximized) WindowState = WindowState.Maximized;
        }
        Nav.Visibility = Scroll.Visibility = Footer.Visibility = MaximizeBtn.Visibility =
            compact ? Visibility.Collapsed : Visibility.Visible;
        CompactView.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        MiniBtn.Content = compact ? "\uE8A7" : "\uE740";
        MiniBtn.ToolTip = compact ? "Full window (Ctrl+5)" : "Floating mini-player (Ctrl+5)";
        System.Windows.Automation.AutomationProperties.SetName(MiniBtn, (string)MiniBtn.ToolTip);
        Activate();
    }
}
