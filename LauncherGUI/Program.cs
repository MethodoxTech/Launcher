using Avalonia;

namespace LauncherGUI
{
    internal static class Program
    {
        /// <summary>A configuration file to open instead of lc's, from --configuration; for trying the GUI on a copy.</summary>
        public static string? ConfigurationOverride { get; private set; }

        // Initialization code. Don't use any Avalonia, third-party APIs or any SynchronizationContext-reliant code before AppMain is called: things aren't initialized yet and stuff might break.
        [STAThread]
        public static int Main(string[] args)
        {
            for (int index = 0; index < args.Length; index++)
            {
                if ((args[index] == "--configuration" || args[index] == "-c") && index + 1 < args.Length)
                {
                    ConfigurationOverride = args[index + 1];
                    index++;
                }
                else if (args[index] == "--help" || args[index] == "-h")
                {
                    Console.WriteLine("LauncherGUI [--configuration <file>]: browse, preview, launch and edit the shortcuts lc launches.");
                    return 0;
                }
            }
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
    }
}
