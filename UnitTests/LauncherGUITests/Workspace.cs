using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LauncherGUI;
using LauncherGUI.Services;
using LauncherGUI.Views;
using System.Runtime.InteropServices;

namespace LauncherGUITests
{
    /// <summary>A scratch folder with a configuration file and real targets to point at: pictures, a text file, a folder of them, a program and a command.</summary>
    public sealed class Workspace : IDisposable
    {
        public Workspace()
        {
            Root = Directory.CreateTempSubdirectory("launcher-gui-tests").FullName;
            Photos = Path.Combine(Root, "Photos");
            Directory.CreateDirectory(Photos);
            Directory.CreateDirectory(Path.Combine(Photos, "Archive"));
            Sunset = Path.Combine(Photos, "Sunset.png");
            WritePicture(Sunset, 640, 400, Color.Parse("#FF7A3D"), Color.Parse("#5B2A86"));
            WritePicture(Path.Combine(Photos, "Lake.png"), 400, 300, Color.Parse("#2E8BC0"), Color.Parse("#0C2D48"));
            WritePicture(Path.Combine(Photos, "Forest.png"), 300, 300, Color.Parse("#7FB77E"), Color.Parse("#1E3F20"));
            File.WriteAllText(Path.Combine(Photos, "captions.txt"), "Sunset - from the pier\nLake - morning\n");
            Notes = Path.Combine(Root, "Notes.md");
            File.WriteAllText(Notes, "# Weekly notes\n\n- Ship Launcher GUI\n- Review installer\n- Plan the next round\n");
            Tool = Path.Combine(Root, "Tool.exe");
            File.WriteAllBytes(Tool, [0x4D, 0x5A, 0x00, 0x00]);
            ConfigurationPath = Path.Combine(Root, "Configurations.yaml");
            File.WriteAllText(ConfigurationPath,
                "# Format: <Name>: <Path>\n" +
                "# Notes:\n" +
                "#   Use ! to start verbatim\n" +
                "#   Use !? to monitor process outputs\n" +
                "\n" +
                "# Configurations\n" +
                $"photos: {Photos}\n" +
                $"sunset: {Sunset}\n" +
                $"notes: {Notes}\n" +
                $"tool: {Tool}\n" +
                "docs: https://github.com/MethodoxTech/Launcher\n" +
                "greet: !?echo hello from lc\n" +
                $"old: {Path.Combine(Root, "Gone")}\n");
            SettingsPath = Path.Combine(Root, "GUI.json");
        }

        public string Root { get; }
        public string Photos { get; }
        public string Sunset { get; }
        public string Notes { get; }
        public string Tool { get; }
        public string ConfigurationPath { get; }
        public string SettingsPath { get; }
        private readonly List<MainWindow> _windows = [];

        /// <summary>The main window over this workspace's file, with web previews off so that no test reaches the network.</summary>
        public MainWindow OpenWindow(bool tiles = false)
        {
            GuiSettings settings = GuiSettings.Load(SettingsPath);
            settings.WebPreviews = false;
            settings.View = tiles ? EntryView.Tiles : EntryView.List;
            MainWindow window = App.CreateMainWindow(ConfigurationPath, settings, new WebPreviewService(Path.Combine(Root, "WebPreviews")));
            window.Width = 1100;
            window.Height = 700;
            window.Show();
            _windows.Add(window);
            Pump();
            return window;
        }

        /// <summary>Let background work - disk lookups, thumbnails, previews - finish and its results reach the window.</summary>
        public static void Pump(int milliseconds = 600)
        {
            int rounds = Math.Max(1, milliseconds / 20);
            for (int round = 0; round < rounds; round++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(20);
            }
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Save what the window shows now as a PNG under the screenshot folder, for a person to look at.</summary>
        public static string Capture(Window window, string name)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            string folder = Environment.GetEnvironmentVariable("LAUNCHER_GUI_SCREENSHOTS") ?? Path.Combine(Path.GetTempPath(), "launcher-gui-screenshots");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name + ".png");
            frame!.Save(path);
            return path;
        }

        private static void WritePicture(string path, int width, int height, Color top, Color bottom)
        {
            using WriteableBitmap bitmap = new(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (ILockedFramebuffer buffer = bitmap.Lock())
            {
                byte[] row = new byte[width * 4];
                for (int y = 0; y < height; y++)
                {
                    double t = (double)y / Math.Max(1, height - 1);
                    for (int x = 0; x < width; x++)
                    {
                        // A diagonal stripe, so that a picture shown stretched or cropped is easy to tell from one shown whole.
                        bool stripe = ((x + y) / 24) % 6 == 0;
                        byte r = (byte)(top.R * (1 - t) + bottom.R * t);
                        byte g = (byte)(top.G * (1 - t) + bottom.G * t);
                        byte b = (byte)(top.B * (1 - t) + bottom.B * t);
                        row[x * 4] = stripe ? (byte)255 : b;
                        row[x * 4 + 1] = stripe ? (byte)255 : g;
                        row[x * 4 + 2] = stripe ? (byte)255 : r;
                        row[x * 4 + 3] = 255;
                    }
                    Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
                }
            }
            bitmap.Save(path);
        }

        public void Dispose()
        {
            foreach (MainWindow window in _windows)
            {
                window.Model?.Store.Dispose();
                window.Model?.Revert();
                window.Close();
            }
            Dispatcher.UIThread.RunJobs();
            try
            {
                Directory.Delete(Root, true);
            }
            catch (IOException)
            {
                // A watcher may still hold the folder for a moment; the temporary folder is cleaned up by the system.
            }
        }
    }
}
