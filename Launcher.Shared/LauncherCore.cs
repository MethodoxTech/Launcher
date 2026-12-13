using ConsoleTables;
using Divooka.Core.Helpers;
using System.Diagnostics.CodeAnalysis;

namespace Launcher.Shared
{
    public static class LauncherCore
    {
        #region Routines
        public static void Launch(string name, string[] args, bool launchWithDefaultProgram)
        {
            Dictionary<string, LaunchOption> configurations = ReadConfigurations();
            if (configurations.TryGetValue(name, out LaunchOption? shortcut))
            {
                try
                {
                    shortcut.Path.Launch(args, launchWithDefaultProgram);
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message);
                }
            }
            else
            {
                Console.WriteLine($"Shortcut {name} is not defined.");
            }
        }
        /// <summary>The shortcuts by name. Lines that are not "name: target" are skipped, and where a name is defined twice the first definition wins; <see cref="ConfigurationDocument.Problems"/> lists both.</summary>
        public static Dictionary<string, LaunchOption> ReadConfigurations()
            => ReadDocument().ToDictionary();
        /// <summary>The whole configuration file, comments and all, for editing.</summary>
        public static ConfigurationDocument ReadDocument()
            => ConfigurationDocument.Load(ConfigurationPath);
        #endregion

        #region Helpers
        public static LaunchOption ParseShortcut(string line)
        {
            if (!TryParseShortcut(line, out LaunchOption? option))
                throw new FormatException($"Not a \"name: target\" line: {line}");
            return option;
        }
        public static bool TryParseShortcut(string line, [NotNullWhen(true)] out LaunchOption? option)
        {
            option = null;
            int splitter = line.IndexOf(':');
            if (splitter <= 0)
                return false;
            string name = line.Substring(0, splitter).Trim();
            string value = line.Substring(splitter + 1).Trim();
            if (name.Length == 0)
                return false;
            option = new LaunchOption(name, Unquote(value));
            return true;
        }
        /// <summary>Remove one pair of quotes around a whole target, so that a quoted path reads as the path, while a command that ends with a quoted argument keeps its closing quote.</summary>
        public static string Unquote(string value)
        {
            if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                return value[1..^1];
            return value;
        }
        public static void PrintAsTable(IEnumerable<LaunchOption> items)
        {
            ConsoleTable table = new("Name", "Type", "Path");
            foreach (LaunchOption item in items)
                table.AddRow(item.Name, item.Type, item.Path);
            table.Write(Format.Minimal);
        }
        public static string ConfigurationFolder
        {
            get
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Launcher");
                Directory.CreateDirectory(path);
                return path;
            }
        }
        public static string ConfigurationPath
        {
            get
            {
                string path = Path.Combine(ConfigurationFolder, "Configurations.yaml");
                if (!File.Exists(path))
                    File.WriteAllText(path, DefaultConfiguration);
                return path;
            }
        }
        /// <summary>What a new configuration file starts with.</summary>
        public const string DefaultConfiguration = """
            # Format: <Name>: <Path>
            # Notes:
            #   Use ! to start verbatim
            #   Use !? to monitor process outputs

            # Configurations
            """;
        /// <summary>The program beside the running one with <paramref name="executableName"/> as its name (".exe" added on Windows); null when it is not there.</summary>
        public static string? FindSiblingProgram(string executableName)
        {
            string? folder = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            string fileName = OperatingSystem.IsWindows() ? executableName + ".exe" : executableName;
            string path = Path.Combine(folder, fileName);
            return File.Exists(path) ? path : null;
        }
        #endregion
    }
}
