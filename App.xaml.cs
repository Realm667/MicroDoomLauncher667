using System.Windows;

namespace QZDL4;

public partial class App : Application
{
    public const string DisplayName = "Micro Doom Launcher 667";
    internal const string ExecutableName = "MicroDoomLauncher667";

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        if (LauncherUpdates.IsInstaller(args, out var installer))
        {
            await LauncherUpdates.InstallAsync(installer, args);
            Shutdown();
            return;
        }

        var checkForUpdates = true;
        if (args.Length is 2 or 3 && args[0] == "--update-finished" && Guid.TryParseExact(args[1], "N", out var update))
        {
            _ = LauncherUpdates.CleanUpAsync(update);
            checkForUpdates = args.Length == 2 || args[2] != "--skip-check-once";
            args = [];
        }
        Associations.UpgradeExecutableName();
        MainWindow = new MainWindow(args, checkForUpdates);
        MainWindow.Show();
    }
}
