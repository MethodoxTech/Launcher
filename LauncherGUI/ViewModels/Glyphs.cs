using Avalonia.Media;
using LauncherGUI.Services;

namespace LauncherGUI.ViewModels
{
    /// <summary>The line drawings that stand in for a target with no picture of its own, one per kind, in a 24-unit box.</summary>
    public static class Glyphs
    {
        private static readonly Dictionary<TargetKind, Geometry> Shapes = new()
        {
            [TargetKind.Folder] = Geometry.Parse("M2.5,6.5 L2.5,19.5 L21.5,19.5 L21.5,8.5 L11.5,8.5 L9.5,6.5 Z"),
            [TargetKind.File] = Geometry.Parse("M6,2.5 L14,2.5 L19.5,8 L19.5,21.5 L6,21.5 Z M14,2.5 L14,8 L19.5,8"),
            [TargetKind.Program] = Geometry.Parse("M3.5,4.5 L20.5,4.5 L20.5,19.5 L3.5,19.5 Z M3.5,8.5 L20.5,8.5 M9,12 L15,12 M9,15.5 L15,15.5"),
            [TargetKind.Website] = Geometry.Parse("M12,2.5 A9.5,9.5 0 1 0 12,21.5 A9.5,9.5 0 1 0 12,2.5 Z M2.5,12 L21.5,12 M12,2.5 C7.5,7 7.5,17 12,21.5 M12,2.5 C16.5,7 16.5,17 12,21.5"),
            [TargetKind.Command] = Geometry.Parse("M2.5,4.5 L21.5,4.5 L21.5,19.5 L2.5,19.5 Z M6.5,9 L10,12 L6.5,15 M12,15.5 L17.5,15.5"),
            [TargetKind.Missing] = Geometry.Parse("M12,3 L22,20.5 L2,20.5 Z M12,9.5 L12,14.5 M12,17 L12,18")
        };
        private static readonly Dictionary<TargetKind, IBrush> Colors = new()
        {
            [TargetKind.Folder] = new SolidColorBrush(Color.Parse("#E0A030")),
            [TargetKind.File] = new SolidColorBrush(Color.Parse("#8A97A4")),
            [TargetKind.Program] = new SolidColorBrush(Color.Parse("#4C8BF5")),
            [TargetKind.Website] = new SolidColorBrush(Color.Parse("#2BA87E")),
            [TargetKind.Command] = new SolidColorBrush(Color.Parse("#9B6DD6")),
            [TargetKind.Missing] = new SolidColorBrush(Color.Parse("#D9534F"))
        };

        public static Geometry Shape(TargetKind kind)
            => Shapes[kind];
        public static IBrush Brush(TargetKind kind)
            => Colors[kind];
        public static string Label(TargetKind kind)
            => kind switch
            {
                TargetKind.Folder => "Folder",
                TargetKind.File => "File",
                TargetKind.Program => "Program",
                TargetKind.Website => "Website",
                TargetKind.Command => "Command",
                _ => "Not found"
            };
        /// <summary>The kind a target appears to be before the disk has been looked at.</summary>
        public static TargetKind Guess(string target)
            => Divooka.Core.Helpers.LaunchOption.GetShortcutType(target) switch
            {
                Divooka.Core.Helpers.LaunchType.Verbatim => TargetKind.Command,
                Divooka.Core.Helpers.LaunchType.URL => TargetKind.Website,
                Divooka.Core.Helpers.LaunchType.Executable => TargetKind.Program,
                _ => TargetKind.File
            };
    }
}
