using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

using System.Runtime.InteropServices;
using System.Windows;

[assembly: InternalsVisibleTo("DualWave.Windows.Checks")]
namespace DualWave.App;

// The portable executable doubles as a per-user installer. No elevation or audio changes.
internal static class LocalInstall
{
    private const string LinkName = "DualWave 0.3.lnk";
    private const string LinkTag = "DualWave 0.3 audio sharing";
    private static string Current => Environment.ProcessPath ?? throw new IOException("Cannot locate the executable.");
    private static readonly string Destination = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DualWave", "0.3", "DualWave.exe");
    private static string Startup => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), LinkName);
    public static bool StartupEnabled => File.Exists(Startup);
    public static bool IsInstalled => string.Equals(Current, Destination, StringComparison.OrdinalIgnoreCase);
#pragma warning disable IL3000
    public static bool CanInstall => Assembly.GetExecutingAssembly().Location.Length == 0 && !IsInstalled;
#pragma warning restore IL3000

    public static Task Install()
    {
        if (!CanInstall) throw new IOException("Use the standalone DualWave executable to install.");
        return InstallAt(Current, Destination, Environment.GetFolderPath(Environment.SpecialFolder.Programs));
    }

    internal static async Task InstallAt(string source, string destination, string programs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        // A copy is never allowed to replace an existing installation.
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await Task.Run(() => File.Copy(source, temporary, false));
            File.Move(temporary, destination, false);
            try { WriteShortcutAt(programs, destination); }
            catch
            {
                // Roll back only the file just created by this installation.
                File.Delete(destination);
                throw;
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }

    }

    private static string Target => File.Exists(Destination) && File.Exists(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), LinkName))
        ? Destination : Current;
    public static void Desktop() => WriteShortcut(Environment.SpecialFolder.DesktopDirectory, Target);
    public static void SetStartup(bool enabled) => WriteShortcut(Environment.SpecialFolder.Startup, Target, !enabled);

    private static void WriteShortcut(Environment.SpecialFolder folder, string target, bool remove = false)
    {
        WriteShortcutAt(Environment.GetFolderPath(folder), target, remove);
    }

    internal static void WriteShortcutAt(string directory, string target, bool remove = false)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new IOException("Windows could not locate this folder.");
        string path = Path.Combine(directory, LinkName);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try
            {
                if (File.Exists(path) && (string)link.Description != LinkTag)
                    throw new IOException("A different shortcut already uses this name. It was left untouched.");
                if (remove) { File.Delete(path); return; }
                link.Description = LinkTag;
                link.TargetPath = target;
                link.WorkingDirectory = Path.GetDirectoryName(target);
                link.Arguments = "";
                link.IconLocation = target + ",0";
                link.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}

public partial class MainWindow
{
    private void NoticesClick(object sender, RoutedEventArgs e)
    {
        var assembly = typeof(MainWindow).Assembly;
        var text = new System.Text.StringBuilder();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".txt")).Order())
        {
            using var file = new StreamReader(assembly.GetManifestResourceStream(name)!);
            text.AppendLine(name).AppendLine().AppendLine(file.ReadToEnd()).AppendLine();
        }
        new Window
        {
            Title = "DualWave · Third-party notices",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 720,
            Height = 480,
            Background = Background,
            Content = new System.Windows.Controls.TextBox
            {
                Text = text.ToString(),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Margin = new Thickness(12)
            }
        }.Show();
    }

    private async void InstallClick(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        try
        {
            await LocalInstall.Install();
            InstallBtn.Content = "Installed";
            InstallInfo.Text = "Installed in your local Programs folder. Launch DualWave 0.3 from Start.";
        }
        catch (Exception ex)
        {
            InstallBtn.IsEnabled = true;
            InstallInfo.Text = "Install could not finish. " + ex.Message;
        }
    }

    private void DesktopClick(object sender, RoutedEventArgs e)
    {
        try { LocalInstall.Desktop(); InstallInfo.Text = "Desktop shortcut created."; }
        catch (Exception ex) { InstallInfo.Text = "Shortcut unavailable. " + ex.Message; }
    }

    private void StartupClick(object sender, RoutedEventArgs e)
    {
        try
        {
            LocalInstall.SetStartup(StartupBox.IsChecked == true);
            InstallInfo.Text = StartupBox.IsChecked == true ? "DualWave will open idle at sign-in." : "Sign-in launch disabled.";
        }
        catch (Exception ex)
        {
            StartupBox.IsChecked = LocalInstall.StartupEnabled;
            InstallInfo.Text = "Sign-in preference unchanged. " + ex.Message;
        }
    }
}



