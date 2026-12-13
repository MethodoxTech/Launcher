using Avalonia;
using Avalonia.Headless;
using LauncherGUI;

[assembly: AvaloniaTestApplication(typeof(LauncherGUITests.TestAppBuilder))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace LauncherGUITests
{
    public static class TestAppBuilder
    {
        /// <summary>The GUI's own App, its Launcher theme and Inter font, drawn by Skia so that screenshots show what a person would see.</summary>
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UseSkia()
                .WithInterFont()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions
                {
                    UseHeadlessDrawing = false
                });
    }
}
