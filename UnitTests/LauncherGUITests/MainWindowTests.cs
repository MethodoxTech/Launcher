using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Launcher.Shared;
using LauncherGUI.Services;
using LauncherGUI.ViewModels;
using LauncherGUI.Views;

namespace LauncherGUITests
{
    /// <summary>The GUI driven headlessly over a real configuration file: what it shows, and what it writes back for lc to read.</summary>
    public sealed class MainWindowTests
    {
        private static MainViewModel ModelOf(MainWindow window)
            => window.Model!;

        [AvaloniaFact]
        public void ItListsTheFilesEntriesAndWhatEachTurnedOutToBe()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            Assert.Equal(["photos", "sunset", "notes", "tool", "docs", "greet", "old"], model.Entries.Select(entry => entry.Name));
            Dictionary<string, TargetKind> kinds = model.Entries.ToDictionary(entry => entry.Name, entry => entry.Kind);
            Assert.Equal(TargetKind.Folder, kinds["photos"]);
            Assert.Equal(TargetKind.File, kinds["sunset"]);
            Assert.Equal(TargetKind.Program, kinds["tool"]);
            Assert.Equal(TargetKind.Website, kinds["docs"]);
            Assert.Equal(TargetKind.Command, kinds["greet"]);
            Assert.Equal(TargetKind.Missing, kinds["old"]);
            // The picture file gets its own thumbnail in the list.
            Assert.True(model.Entries.Single(entry => entry.Name == "sunset").HasThumbnail);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "tool");
            Assert.True(model.ShowsArguments);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "photos");
            Assert.False(model.ShowsArguments);
            model.SelectedEntry = null;
            Workspace.Capture(window, "01-list");
        }

        [AvaloniaFact]
        public void SelectingAPictureShowsItAndAFolderShowsItsContents()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "sunset");
            Workspace.Pump(900);
            TextBlock caption = window.FindControl<TextBlock>("PreviewCaption")!;
            Assert.Equal("PNG file · 640 × 400 · " + PreviewBuilder.FormatSize(new FileInfo(workspace.Sunset).Length), caption.Text);
            Assert.IsType<Image>(window.FindControl<ContentControl>("PreviewHost")!.Content);
            Workspace.Capture(window, "02-picture-preview");

            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "photos");
            Workspace.Pump(900);
            Assert.Equal("Folder · 1 folder, 4 files", caption.Text);
            Workspace.Capture(window, "03-folder-preview");

            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "notes");
            Workspace.Pump(900);
            Assert.StartsWith("MD file", caption.Text);
            Workspace.Capture(window, "04-text-preview");
        }

        [AvaloniaFact]
        public void TheThumbnailViewIsKeptAsAPreference()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow(tiles: true);
            MainViewModel model = ModelOf(window);
            Workspace.Pump(900);
            Assert.True(model.IsTiles);
            Assert.Equal(192, model.Entries.Single(entry => entry.Name == "sunset").ThumbnailSize);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "photos");
            Workspace.Pump(900);
            Workspace.Capture(window, "05-tiles");
            model.IsTiles = false;
            Assert.Equal(EntryView.List, GuiSettings.Load(workspace.SettingsPath).View);
        }

        [AvaloniaFact]
        public void EditingAnEntryRewritesOnlyItsLine()
        {
            using Workspace workspace = new();
            string before = File.ReadAllText(workspace.ConfigurationPath);
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "docs");
            model.DraftName = "launcher-docs";
            model.DraftText = "https://github.com/MethodoxTech/Launcher#readme";
            Assert.True(model.IsDirty);
            Assert.True(model.CanSave);
            Workspace.Pump(400);
            Workspace.Capture(window, "06-editing");
            Assert.True(model.Save());
            string after = File.ReadAllText(workspace.ConfigurationPath);
            Assert.Equal(before.Replace("docs: https://github.com/MethodoxTech/Launcher\n", "launcher-docs: https://github.com/MethodoxTech/Launcher#readme\n"), after);
            Assert.Equal("Saved launcher-docs", model.Status);
            Assert.Equal("launcher-docs", model.SelectedEntry!.Name);
            Assert.False(model.IsDirty);
        }

        [AvaloniaFact]
        public void ANewShortcutIsValidatedThenAppendedWhereLcCreateWouldPutIt()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.BeginNew();
            model.DraftName = "notes";
            model.DraftText = workspace.Root;
            Assert.Equal("Another shortcut is already called \"notes\".", model.NameError);
            Assert.False(model.CanSave);
            model.DraftName = "-scratch";
            Assert.Equal("A name cannot start with \"-\", which lc reads as an option.", model.NameError);
            Workspace.Pump(500);
            Workspace.Capture(window, "07-new-invalid");
            model.DraftName = "scratch";
            Assert.True(model.CanSave);
            Assert.True(model.Save());
            Assert.EndsWith($"scratch: {workspace.Root}\n", File.ReadAllText(workspace.ConfigurationPath));
            Assert.Equal(workspace.Root, LauncherCoreRead(workspace)["scratch"]);
        }

        [AvaloniaFact]
        public void ACommandIsWrittenWithItsPrefixAndItsOutputIsShown()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "greet");
            Assert.True(model.DraftIsCommand);
            Assert.True(model.DraftShowOutput);
            Assert.Equal("echo hello from lc", model.DraftText);
            Assert.False(model.ShowsArguments);
            Assert.False(model.CanOpen);
            if (!OperatingSystem.IsWindows())
            {
                model.Launch(false);
                for (int attempt = 0; attempt < 50 && !model.Output.Contains("exited"); attempt++)
                    Workspace.Pump(100);
                Assert.Contains("hello from lc", model.Output);
                Assert.Contains("[echo exited with code 0]", model.Output);
            }
            Workspace.Pump(600);
            Workspace.Capture(window, "08-command-output");

            model.DraftShowOutput = false;
            Assert.Equal("!echo hello from lc", model.DraftTarget);
            Assert.True(model.Save());
            Assert.Contains("greet: !echo hello from lc\n", File.ReadAllText(workspace.ConfigurationPath));
        }

        [AvaloniaFact]
        public void DeleteDuplicateAndMoveKeepCommentsWhereTheyAre()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "tool");
            model.Duplicate();
            Assert.Equal("tool-copy", model.SelectedEntry!.Name);
            model.Move(-1);
            model.Move(-1);
            Assert.Equal(["photos", "sunset", "tool-copy", "notes", "tool", "docs", "greet", "old"], model.Entries.Select(entry => entry.Name));
            model.Delete();
            Assert.DoesNotContain("tool-copy", File.ReadAllText(workspace.ConfigurationPath));
            Assert.StartsWith("# Format: <Name>: <Path>\n# Notes:\n#   Use ! to start verbatim\n#   Use !? to monitor process outputs\n\n# Configurations\nphotos:", File.ReadAllText(workspace.ConfigurationPath));
        }

        [AvaloniaFact]
        public void SearchFiltersLikeLcSearchAndEnterPicksTheMatch()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            model.SearchText = "github";
            Assert.Equal(["docs"], model.Entries.Select(entry => entry.Name));
            model.SearchText = "^(no|ph)";
            Assert.Equal(["photos", "notes"], model.Entries.Select(entry => entry.Name));
            // A half-typed pattern is matched as text rather than rejected.
            model.SearchText = "photos(";
            Assert.Empty(model.Entries);
            Assert.True(model.NoMatches);
            model.SearchText = "sun";
            Assert.Equal("sunset", model.LaunchCandidate()!.Name);
            Assert.Equal("sunset", model.SelectedEntry!.Name);
            Workspace.Pump(900);
            Workspace.Capture(window, "09-search");
        }

        [AvaloniaFact]
        public void AChangeMadeByLcElsewhereIsPickedUp()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            // What "lc --create music D:\Music" does to the file.
            ConfigurationDocument document = ConfigurationDocument.Load(workspace.ConfigurationPath);
            document.Add("music", "D:\\Music");
            document.Save(workspace.ConfigurationPath);
            for (int attempt = 0; attempt < 40 && !model.Entries.Any(entry => entry.Name == "music"); attempt++)
                Workspace.Pump(100);
            Assert.Contains(model.Entries, entry => entry.Name == "music");
        }

        [AvaloniaFact]
        public void UnsavedChangesSurviveAReloadAndProblemsAreReported()
        {
            using Workspace workspace = new();
            File.AppendAllText(workspace.ConfigurationPath, "this line has no colon\nnotes: C:\\Elsewhere\n");
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            Assert.True(model.HasProblems);
            Assert.Equal(2, model.Problems.Count);
            Assert.True(model.Entries.Last().HasProblem);
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "tool");
            model.DraftText = workspace.Notes;
            model.ReloadFromDisk(true);
            Assert.True(model.IsDirty);
            Assert.Equal(workspace.Notes, model.DraftText);
            Workspace.Pump(600);
            Workspace.Capture(window, "10-problems");
        }

        [AvaloniaFact]
        public void DroppedPathsAndAddressesGetTypableNames()
        {
            Assert.Equal("sunset", MainViewModel.SuggestName("C:\\Photos\\Sunset.png"));
            Assert.Equal("my-projects", MainViewModel.SuggestName("/home/me/My Projects/"));
            Assert.Equal("github-methodoxtech", MainViewModel.SuggestName("https://www.github.com/MethodoxTech/Launcher"));
            Assert.Equal("example", MainViewModel.SuggestName("https://example.com/"));

            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = ModelOf(window);
            int added = model.AddTargets([workspace.Notes, "https://example.com/"]);
            Assert.Equal(2, added);
            Assert.Equal(["notes-2", "example"], model.Entries.TakeLast(2).Select(entry => entry.Name));
        }

        [AvaloniaFact]
        public void TheEmptyFileShowsWhatToDo()
        {
            using Workspace workspace = new();
            File.WriteAllText(workspace.ConfigurationPath, LauncherCore.DefaultConfiguration);
            MainWindow window = workspace.OpenWindow();
            Assert.True(ModelOf(window).IsEmpty);
            Workspace.Pump(300);
            Workspace.Capture(window, "11-empty");
        }

        private static Dictionary<string, string> LauncherCoreRead(Workspace workspace)
            => ConfigurationDocument.Load(workspace.ConfigurationPath).ToDictionary().ToDictionary(pair => pair.Key, pair => pair.Value.Path);
    }
}
