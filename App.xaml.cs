using System.Windows;
using Kith.Services;
using Kith.Views;

namespace Kith;

public partial class App : Application
{
    public ThemeService ThemeService { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = new SettingsService();
        ThemeService = new ThemeService();
        ThemeService.ApplyTheme(settings.Theme);

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
