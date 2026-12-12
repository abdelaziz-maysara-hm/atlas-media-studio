using System.Windows;
using AtlasMediaStudio.Services;
using AtlasMediaStudio.ViewModels;

namespace AtlasMediaStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Atlas Media Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var dark = ThemeSettings.LoadDark();
        ThemeManager.Apply(dark);
        var dialogs = new WindowsDialogs();
        var runtime = new FfmpegRuntime();
        runtime.Refresh();
        var shell = new ShellViewModel(runtime, dialogs, dark);
        var window = new MainWindow { DataContext = shell };
        MainWindow = window;
        window.Show();
    }
}
