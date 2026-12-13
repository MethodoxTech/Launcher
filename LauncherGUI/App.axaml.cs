using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Launcher.Shared;
using LauncherGUI.Services;
using LauncherGUI.ViewModels;
using LauncherGUI.Views;

namespace LauncherGUI
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.MainWindow = CreateMainWindow(Program.ConfigurationOverride);
            base.OnFrameworkInitializationCompleted();
        }

        /// <summary>The main window over <paramref name="configurationPath"/>, or over lc's own configuration file when it is null.</summary>
        public static MainWindow CreateMainWindow(string? configurationPath, GuiSettings? settings = null, WebPreviewService? web = null)
        {
            ConfigurationStore store = new(configurationPath ?? LauncherCore.ConfigurationPath);
            ThumbnailService thumbnails = new(web ?? new WebPreviewService());
            GuiSettings preferences = settings ?? GuiSettings.Load();
            if (Current != null)
                Appearance.Apply(Current, preferences);
            MainViewModel model = new(store, thumbnails, preferences, action => Dispatcher.UIThread.Post(action));
            return new MainWindow(model);
        }
    }
}
