using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Converters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using LauncherGUI.Services;
using LauncherGUI.ViewModels;
using LauncherGUI.Views;
using Avalonia.VisualTree;
using System.Globalization;

namespace LauncherGUITests
{
    /// <summary>The settings window and what each setting does to the main window, applied at once and kept in GUI.json.</summary>
    public sealed class SettingsTests
    {
        private static Color BrushColor(Window window, string key)
        {
            Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out object? found), key + " is not defined");
            return Assert.IsAssignableFrom<ISolidColorBrush>(found).Color;
        }

        [AvaloniaFact]
        public void ThemeAndAccentApplyAtOnceAndAreKept()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = window.Model!;
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "sunset");
            Workspace.Pump(900);
            Assert.Equal(Color.Parse("#E6EBF4"), BrushColor(window, "Lc.WindowBrush"));

            SettingsWindow settings = window.ShowSettings()!;
            Workspace.Pump();
            Workspace.Capture(settings, "12-settings");
            // Asking again brings the same window forward rather than opening a second.
            Assert.Same(settings, window.ShowSettings());

            model.Preferences.ThemeIndex = (int)ThemeChoice.Dark;
            model.Preferences.Swatches.Single(swatch => swatch.Name == "Orange").IsSelected = true;
            Workspace.Pump();
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.Equal(Color.Parse("#1A1616"), BrushColor(window, "Lc.WindowBrush"));
            Assert.Equal(Color.Parse("#E2690C"), BrushColor(window, "Lc.AccentBrush"));
            Assert.True(model.Preferences.Swatches.Single(swatch => swatch.Name == "Orange").IsSelected);
            Assert.False(model.Preferences.Swatches.Single(swatch => swatch.Name == "Blue").IsSelected);
            Workspace.Capture(settings, "13-settings-dark");
            Workspace.Capture(window, "14-dark-orange");

            // A colour of one's own is taken once it reads as one, and not before.
            model.Preferences.AccentText = "#12";
            Assert.True(model.Preferences.AccentError);
            Assert.Equal("#E2690C", model.Settings.Accent);
            model.Preferences.AccentText = "7a5cfa";
            Assert.False(model.Preferences.AccentError);
            Assert.Equal("#7A5CFA", model.Settings.Accent);
            Assert.Equal(Color.Parse("#7A5CFA"), BrushColor(window, "Lc.AccentBrush"));
            Assert.DoesNotContain(model.Preferences.Swatches, swatch => swatch.IsSelected);

            GuiSettings saved = GuiSettings.Load(workspace.SettingsPath);
            Assert.Equal(ThemeChoice.Dark, saved.Theme);
            Assert.Equal("#7A5CFA", saved.Accent);

            model.Preferences.Reset();
            Workspace.Pump();
            Assert.Equal(ThemeChoice.System, GuiSettings.Load(workspace.SettingsPath).Theme);
            Assert.Equal(Appearance.DefaultAccent, GuiSettings.Load(workspace.SettingsPath).Accent);
            Assert.Equal(Color.Parse("#E6EBF4"), BrushColor(window, "Lc.WindowBrush"));
            settings.Close();
        }

        [AvaloniaFact]
        public void CompactNameOrderAndHiddenTargetsReshapeOnlyTheWindow()
        {
            using Workspace workspace = new();
            string before = File.ReadAllText(workspace.ConfigurationPath);
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = window.Model!;
            model.Preferences.DensityIndex = (int)Density.Compact;
            model.Preferences.ShowTargets = false;
            model.Preferences.OrderIndex = (int)EntryOrder.Name;
            Workspace.Pump();

            Assert.Equal(["docs", "greet", "notes", "old", "photos", "sunset", "tool"], model.Entries.Select(entry => entry.Name));
            Assert.Contains("notargets", window.Classes);
            Assert.Equal(32.0, window.FindResource("Lc.ListRowHeight"));
            // Moving up or down means nothing in name order, so the buttons go.
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "notes");
            Workspace.Pump(900);
            Assert.False(model.IsFileOrder);
            Assert.False(model.CanMoveUp);
            Workspace.Capture(window, "15-compact-by-name");
            // The file is not reordered: only the window is.
            Assert.Equal(before, File.ReadAllText(workspace.ConfigurationPath));

            // Deleting asks first by default, with the answer that cannot be taken back in the danger colour.
            Task<string?> question = ChoiceDialog.ShowDestructiveAsync(window, "Delete notes?", "The line for notes is removed from the configuration file.", "Delete", "Cancel");
            Workspace.Pump();
            Window dialog = window.OwnedWindows.Single();
            Workspace.Capture(dialog, "18-delete-question");
            dialog.Close("Cancel");
            Workspace.Pump();
            Assert.Equal("Cancel", question.Result);

            model.Preferences.OrderIndex = (int)EntryOrder.File;
            Assert.Equal(["photos", "sunset", "notes", "tool", "docs", "greet", "old"], model.Entries.Select(entry => entry.Name));
            Assert.True(model.CanMoveUp);
            model.Preferences.Reset();
            Assert.DoesNotContain("notargets", window.Classes);
            Assert.Equal(46.0, window.FindResource("Lc.ListRowHeight"));
        }

        [AvaloniaFact]
        public void ZoomAndTileSizeScaleTheThumbnails()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow(tiles: true);
            MainViewModel model = window.Model!;
            model.Preferences.TileSizeIndex = (int)TileSize.Large;
            model.Preferences.ZoomIndex = 2;
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "sunset");
            Workspace.Pump(1200);
            Assert.Equal(115, GuiSettings.Load(workspace.SettingsPath).Zoom);
            Assert.Equal(204.0, window.FindResource("Lc.TileWidth"));
            Assert.Equal(288, model.PictureSize);
            Assert.Equal(288, model.Entries.Single(entry => entry.Name == "sunset").ThumbnailSize);
            LayoutTransformControl zoom = window.FindControl<LayoutTransformControl>("ZoomHost")!;
            ScaleTransform scale = Assert.IsType<ScaleTransform>(zoom.LayoutTransform);
            Assert.Equal(1.15, scale.ScaleX, 3);
            Workspace.Capture(window, "16-tiles-large-zoomed");
            model.Preferences.Reset();
            Assert.Null(zoom.LayoutTransform);
        }

        [AvaloniaFact]
        public void AChosenPictureFollowsItsShortcut()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow(tiles: true);
            MainViewModel model = window.Model!;
            EntryViewModel docs = model.Entries.Single(entry => entry.Name == "docs");
            Assert.False(docs.HasThumbnail);
            model.SelectedEntry = docs;
            Assert.False(model.HasCustomPicture);
            model.SetPicture(workspace.Sunset);
            Workspace.Pump(900);
            Assert.True(model.HasCustomPicture);
            Assert.True(model.Entries.Single(entry => entry.Name == "docs").HasThumbnail);
            Assert.Equal(workspace.Sunset, GuiSettings.Load(workspace.SettingsPath).Pictures["docs"]);
            Workspace.Capture(window, "17-chosen-picture");

            // Renaming carries the picture; lc's file never hears of it.
            model.DraftName = "launcher-site";
            Assert.True(model.Save());
            Workspace.Pump(900);
            Dictionary<string, string> pictures = GuiSettings.Load(workspace.SettingsPath).Pictures;
            Assert.False(pictures.ContainsKey("docs"));
            Assert.Equal(workspace.Sunset, pictures["launcher-site"]);
            Assert.True(model.Entries.Single(entry => entry.Name == "launcher-site").HasThumbnail);
            Assert.DoesNotContain("Sunset", File.ReadAllLines(workspace.ConfigurationPath).Single(line => line.StartsWith("launcher-site:")));

            model.ClearPicture();
            Workspace.Pump(900);
            Assert.False(model.HasCustomPicture);
            Assert.False(model.Entries.Single(entry => entry.Name == "launcher-site").HasThumbnail);
            Assert.Empty(GuiSettings.Load(workspace.SettingsPath).Pictures);

            // Deleting a shortcut forgets its picture, without asking when the settings say not to.
            model.SetPicture(workspace.Sunset);
            model.Preferences.ConfirmDelete = false;
            _ = window.DeleteAsync();
            Workspace.Pump();
            Assert.DoesNotContain(model.Entries, entry => entry.Name == "launcher-site");
            Assert.Empty(GuiSettings.Load(workspace.SettingsPath).Pictures);
        }

        [AvaloniaFact]
        public void AfterLaunchingTheWindowCanStepAside()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = window.Model!;
            model.Preferences.AfterLaunchIndex = (int)AfterLaunch.Minimize;
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "greet");
            Workspace.Pump();
            // A command whose output is shown keeps the window where it is.
            Assert.True(model.Launch(false));
            Workspace.Pump();
            Assert.Equal(WindowState.Normal, window.WindowState);
            // The same command without its output steps aside.
            model.DraftShowOutput = false;
            Assert.True(model.Launch(false));
            Workspace.Pump();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            model.Revert();
        }

        [AvaloniaFact]
        public void EveryAccentTintsTheNeutralsInBothThemes()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            MainViewModel model = window.Model!;
            model.SelectedEntry = model.Entries.Single(entry => entry.Name == "sunset");
            Workspace.Pump(900);
            (string Accent, ThemeChoice Theme, string Name)[] cases =
            [
                ("#2B9A5A", ThemeChoice.Light, "green-light"),
                ("#D6409F", ThemeChoice.Light, "pink-light"),
                ("#687076", ThemeChoice.Light, "graphite-light"),
                ("#00A3FF", ThemeChoice.Light, "custom-light"),
                ("#2F6FEB", ThemeChoice.Dark, "blue-dark"),
                ("#8E4EC6", ThemeChoice.Dark, "violet-dark"),
                ("#2B9A5A", ThemeChoice.Dark, "green-dark")
            ];
            foreach ((string accent, ThemeChoice theme, string name) in cases)
            {
                model.Preferences.ThemeIndex = (int)theme;
                model.Preferences.AccentText = accent;
                Workspace.Pump();
                Color background = BrushColor(window, "Lc.WindowBrush");
                Color surface = BrushColor(window, "Lc.SurfaceBrush");
                // The tint is a trace: the window stays a near-white or a near-black, never a colour of its own.
                double luminance = Appearance.Luminance(background);
                Assert.True(theme == ThemeChoice.Light ? luminance > 0.75 : luminance < 0.02, $"{name}: window {background}");
                Assert.NotEqual(background, surface);
                Workspace.Capture(window, "20-accent-" + name);
            }
            model.Preferences.Reset();
        }

        [AvaloniaFact]
        public void TheMoreMenuDrawsWithTheTheme()
        {
            using Workspace workspace = new();
            MainWindow window = workspace.OpenWindow();
            Button more = window.FindControl<Button>("MoreButton")!;
            MenuFlyout menu = Assert.IsType<MenuFlyout>(more.Flyout);
            menu.ShowAt(more);
            Workspace.Pump();
            Assert.True(menu.IsOpen);
            // The headless platform has no popup windows, so the menu opens in the window's overlay layer and shows in its picture.
            MenuFlyoutPresenter presenter = window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single();
            Assert.True(presenter.Bounds.Width > 150);
            Assert.True(presenter.Bounds.Height > 100);
            Workspace.Capture(window, "19-more-menu");
            menu.Hide();
        }

        [AvaloniaFact]
        public void TheSettingsShortcutReadsAsTyped()
        {
            object? text = new PlatformKeyGestureConverter().Convert(KeyGesture.Parse("Ctrl+OemComma"), typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Equal("Ctrl+,", text);
        }
    }
}
