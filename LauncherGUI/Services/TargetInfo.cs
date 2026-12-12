using Divooka.Core.Helpers;

namespace LauncherGUI.Services
{
    /// <summary>What a target is once looked at on disk, which is what decides its glyph, its preview and the actions offered for it.</summary>
    public enum TargetKind
    {
        Folder,
        File,
        Program,
        Website,
        Command,
        Missing
    }

    /// <summary>
    /// A target as lc will treat it, read the same way: "!" starts a command whose program is everything up to the first space, "http" a website, ".exe" a program, anything else a disk location.
    /// </summary>
    public sealed record TargetInfo(string Target, LaunchType LaunchType, TargetKind Kind, string? LocalPath, string? Program, string? ProgramPath, string Arguments, string? ArgumentPath, bool ShowsOutput, Uri? Url)
    {
        /// <summary>The path whose picture stands for the target: the file or folder itself, a command's file argument, or its program.</summary>
        public string? PicturePath => Kind switch
        {
            TargetKind.Command => ArgumentPath ?? ProgramPath,
            TargetKind.Folder or TargetKind.File or TargetKind.Program => LocalPath,
            _ => null
        };

        public static TargetInfo Resolve(string target)
        {
            LaunchType type = LaunchOption.GetShortcutType(target);
            switch (type)
            {
                case LaunchType.Verbatim:
                    return ResolveCommand(target);
                case LaunchType.URL:
                    Uri? url = Uri.TryCreate(target, UriKind.Absolute, out Uri? parsed) ? parsed : null;
                    return new TargetInfo(target, type, TargetKind.Website, null, null, null, string.Empty, null, false, url);
                case LaunchType.Executable:
                    bool programExists = SafeFileExists(target);
                    return new TargetInfo(target, type, programExists ? TargetKind.Program : TargetKind.Missing, target, null, null, string.Empty, null, false, null);
                default:
                    TargetKind kind = SafeDirectoryExists(target) ? TargetKind.Folder : SafeFileExists(target) ? TargetKind.File : TargetKind.Missing;
                    return new TargetInfo(target, type, kind, target, null, null, string.Empty, null, false, null);
            }
        }

        private static TargetInfo ResolveCommand(string target)
        {
            string command = target[1..];
            bool showsOutput = command.StartsWith('?');
            if (showsOutput)
                command = command[1..];
            // Divooka.Core's launcher takes the program as everything before the first space, so the preview does the same and shows what will actually run.
            string program = command.Split(' ').First();
            string arguments = command[program.Length..].Trim();
            string? programPath = FindProgram(program);
            string? argumentPath = FindPathArgument(arguments);
            return new TargetInfo(target, LaunchType.Verbatim, TargetKind.Command, null, program, programPath, arguments, argumentPath, showsOutput, null);
        }

        /// <summary>Where <paramref name="program"/> is found: as a path, or on PATH with Windows' executable extensions; null when nowhere.</summary>
        public static string? FindProgram(string program)
        {
            if (string.IsNullOrWhiteSpace(program))
                return null;
            List<string> extensions = [string.Empty];
            if (OperatingSystem.IsWindows())
            {
                string pathExtensions = Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD";
                extensions.AddRange(pathExtensions.Split(';', StringSplitOptions.RemoveEmptyEntries));
            }
            if (program.Contains(Path.DirectorySeparatorChar) || program.Contains(Path.AltDirectorySeparatorChar))
            {
                foreach (string extension in extensions)
                {
                    if (SafeFileExists(program + extension))
                        return Path.GetFullPath(program + extension);
                }
                return null;
            }
            string searchPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string folder in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (string extension in extensions)
                {
                    string candidate;
                    try
                    {
                        candidate = Path.Combine(folder.Trim('"'), program + extension);
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }
                    if (SafeFileExists(candidate))
                        return candidate;
                }
            }
            return null;
        }

        /// <summary>The first argument that names an existing file or folder, quoted or not.</summary>
        public static string? FindPathArgument(string arguments)
        {
            foreach (string argument in ArgumentSplitter.Split(arguments))
            {
                if (argument.Length < 2)
                    continue;
                if (SafeDirectoryExists(argument) || SafeFileExists(argument))
                    return argument;
            }
            // An unquoted path with spaces is several tokens; try the whole remainder as one.
            string whole = arguments.Trim().Trim('"');
            if (whole.Length >= 2 && (SafeDirectoryExists(whole) || SafeFileExists(whole)))
                return whole;
            return null;
        }

        private static bool SafeFileExists(string path)
        {
            try
            {
                return File.Exists(path);
            }
            catch (Exception)
            {
                return false;
            }
        }
        private static bool SafeDirectoryExists(string path)
        {
            try
            {
                return Directory.Exists(path);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
