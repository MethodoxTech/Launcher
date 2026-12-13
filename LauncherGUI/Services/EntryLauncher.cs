using Divooka.Core.Helpers;
using System.Diagnostics;

namespace LauncherGUI.Services
{
    /// <summary>
    /// Launches a target as lc does. On Windows the launch goes through the same Divooka.Core routine lc uses; elsewhere folders, files and websites go to the desktop's opener. A "!?" command's output, which lc prints to its console, is streamed to the caller instead.
    /// </summary>
    public static class EntryLauncher
    {
        /// <summary>Launch <paramref name="target"/> with the arguments typed in <paramref name="arguments"/>; <paramref name="output"/> receives a monitored command's lines and its exit.</summary>
        public static void Launch(string target, string arguments, bool withDefaultProgram, Action<string> output)
        {
            string[] words = ArgumentSplitter.Split(arguments);
            LaunchType type = LaunchOption.GetShortcutType(target);
            if (type == LaunchType.Verbatim && target.StartsWith("!?"))
            {
                MonitorCommand(target[2..], output);
                return;
            }
            if (OperatingSystem.IsWindows())
            {
                // Divooka joins an executable's arguments with spaces, so a word with spaces in it needs its quotes back; for the default program it quotes them itself.
                string[] passed = type == LaunchType.Executable && !withDefaultProgram ? ArgumentSplitter.QuoteForCommandLine(words) : words;
                target.Launch(passed, withDefaultProgram);
                return;
            }
            LaunchElsewhere(target, type, words, withDefaultProgram);
        }

        /// <summary>Open the folder holding <paramref name="path"/> with it selected, as lc does for a disk location.</summary>
        public static void ShowInFolder(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));
                return;
            }
            string? folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (folder != null)
                OpenWithDesktop(folder);
        }

        /// <summary>Open a file, folder or address with whatever the system opens it with.</summary>
        public static void OpenWithDesktop(string path)
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", [path]);
            else
                Process.Start("xdg-open", [path]);
        }

        private static void LaunchElsewhere(string target, LaunchType type, string[] words, bool withDefaultProgram)
        {
            switch (type)
            {
                case LaunchType.Verbatim:
                    target.Launch(words, withDefaultProgram);
                    break;
                case LaunchType.URL:
                    OpenWithDesktop(target);
                    break;
                case LaunchType.Executable:
                    Process.Start(new ProcessStartInfo(target, words) { WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(target)) ?? string.Empty });
                    break;
                default:
                    if (!Directory.Exists(target) && !File.Exists(target))
                        throw new ArgumentException($"Invalid path: {target}");
                    if (withDefaultProgram)
                        OpenWithDesktop(target);
                    else
                        ShowInFolder(target);
                    break;
            }
        }

        private static void MonitorCommand(string command, Action<string> output)
        {
            string program = command.Split(' ').First();
            string arguments = command[program.Length..];
            Process process = new()
            {
                StartInfo = new ProcessStartInfo(program, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null)
                    output(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                    output(e.Data);
            };
            process.Exited += (_, _) =>
            {
                // Let the reader threads drain before reporting the end.
                process.WaitForExit();
                output($"[{program} exited with code {process.ExitCode}]");
                process.Dispose();
            };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
    }
}
