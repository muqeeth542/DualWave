using System.Windows;

namespace DualWave.App;

public partial class App : Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(false, @"Local\DualWave.Mirror.v2", out bool first);
        if (!first)
        {
            MessageBox.Show("DualWave is already open. Check the system tray.", "DualWave");
            Shutdown();
            return;
        }
        // Limit drawing to this process. No Windows graphics settings are changed.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}

