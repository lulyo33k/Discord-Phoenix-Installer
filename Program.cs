namespace DiscordPhoenixInstaller;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        InstallerConfig cfg;
        string? cfgError = null;
        try { cfg = InstallerConfig.Load(); }
        catch (Exception ex) { cfg = new InstallerConfig(); cfgError = ex.Message; }

        Application.Run(new MainForm(cfg, cfgError));
    }
}
