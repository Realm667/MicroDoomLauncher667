using System.Windows;

namespace QZDL4;

public partial class App : Application
{
    public const string DisplayName = "Micro Doom Launcher 667";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MainWindow = new MainWindow(e.Args);
        MainWindow.Show();
    }
}
