using System.Windows;

namespace PFCWpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = new SettingsStore();
        Ui.SetLanguage(settings.Load(out _).English);
        var login = new LoginWindow(new LocalAccountStore(settings.AccountPath));
        if (login.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        MainWindow = new MainWindow(settings);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow.Show();
    }
}
