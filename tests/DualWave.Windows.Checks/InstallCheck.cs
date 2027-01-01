using DualWave.App;

internal static class InstallCheck
{
    // Exercise the copy and Windows shortcut code without touching real Start, Desktop or Startup folders.
    public static async Task Run()
    {
        var root = Directory.CreateTempSubdirectory("DualWave-InstallCheck-");
        try
        {
            string file = Path.Combine(root.FullName, "DualWave.exe");
            string copy = Path.Combine(root.FullName, "Programs", "DualWave.exe");
            string link = Path.Combine(root.FullName, "DualWave 0.3.lnk");
            await File.WriteAllTextAsync(file, "test payload");
            await LocalInstall.InstallAt(file, copy, root.FullName);
            if (!File.Exists(link) || await File.ReadAllTextAsync(copy) != "test payload")
                throw new Exception("Installer did not copy source and create link.");
            await File.WriteAllTextAsync(file, "different payload");
            try
            {
                await LocalInstall.InstallAt(file, copy, root.FullName);
                throw new Exception("Existing installation overwritten");
            }
            catch (IOException) { }
            if (await File.ReadAllTextAsync(copy) != "test payload") throw new Exception("Existing installation changed");
            LocalInstall.WriteShortcutAt(root.FullName, copy, true);
            if (File.Exists(link)) throw new Exception("Shortcut removal failed");
            LocalInstall.WriteShortcutAt(root.FullName, copy);
            if (!File.Exists(link)) throw new Exception("Shortcut creation failed");
            Console.WriteLine("PASS isolated install, existing-file protection, shortcut create/remove");
        }
        finally { root.Delete(true); }
    }
}
