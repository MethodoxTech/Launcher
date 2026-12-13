using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Divooka.Core.Helpers;
using LauncherGUI.Services;
using LauncherGUI.ViewModels;
using System.ComponentModel;

namespace LauncherGUI.Views
{
    public partial class MainWindow : Window
    {
        #region Construction
        /// <summary>For the XAML previewer only.</summary>
        public MainWindow()
        {
            InitializeComponent();
        }
        public MainWindow(MainViewModel model)
        {
            InitializeComponent();
            Model = model;
            DataContext = model;
            Width = model.Settings.Width;
            Height = model.Settings.Height;

            model.DraftTargetChanged += () => _ = DebouncePreviewAsync();
            model.Preferences.Applied += Preferences_Applied;
            model.Launched += Model_Launched;
            model.PropertyChanged += Model_PropertyChanged;
            model.SelectionChangeRequested += entry => _ = AskBeforeSelectingAsync(entry);
            model.Store.ChangedOnDisk += (_, _) => Dispatcher.UIThread.Post(() => Guard(() => model.ReloadFromDisk(false)));
            model.Store.Watch();

            ApplyView();
            ApplyPreferences();
            EntryList.DoubleTapped += EntryList_DoubleTapped;
            EntryList.KeyDown += EntryList_KeyDown;
            SearchBox.KeyDown += SearchBox_KeyDown;
            ArgumentsBox.KeyDown += ArgumentsBox_KeyDown;
            AddHandler(DragDrop.DragEnterEvent, Window_DragOver);
            AddHandler(DragDrop.DragOverEvent, Window_DragOver);
            AddHandler(DragDrop.DragLeaveEvent, Window_DragLeave);
            AddHandler(DragDrop.DropEvent, Window_Drop);
            KeyDown += Window_KeyDown;
            Opened += (_, _) => SearchBox.Focus();
            Closing += Window_Closing;
            _ = RefreshPreviewAsync();
        }
        #endregion

        #region Properties
        public MainViewModel? Model { get; }
        private int _previewVersion;
        private CancellationTokenSource? _previewCancellation;
        private bool _closingConfirmed;
        private SettingsWindow? _settingsWindow;
        #endregion

        #region View
        private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.IsTiles))
                ApplyView();
            else if (e.PropertyName == nameof(MainViewModel.Output))
                OutputBox.CaretIndex = OutputBox.Text?.Length ?? 0;
            else if (e.PropertyName == nameof(MainViewModel.SelectedEntry) && Model?.SelectedEntry != null)
                EntryList.ScrollIntoView(Model.SelectedEntry);
        }
        private void ApplyView()
        {
            if (Model == null)
                return;
            bool tiles = Model.IsTiles;
            EntryList.ItemTemplate = (IDataTemplate)Resources[tiles ? "TileTemplate" : "ListTemplate"]!;
            EntryList.ItemsPanel = tiles
                ? new FuncTemplate<Panel?>(() => new WrapPanel { Orientation = Orientation.Horizontal })
                : new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
            EntryList.Classes.Set("tiles", tiles);
            EntryList.Classes.Set("list", !tiles);
        }
        /// <summary>Show the settings that belong to this window rather than to the whole application: targets under names, zoom, tile size and keeping on top.</summary>
        private void ApplyPreferences()
        {
            if (Model == null)
                return;
            GuiSettings settings = Model.Settings;
            Classes.Set("notargets", !settings.ShowTargets);
            double scale = settings.Zoom / 100.0;
            ZoomHost.LayoutTransform = settings.Zoom == 100 ? null : new ScaleTransform(scale, scale);
            Topmost = settings.AlwaysOnTop;
            (double width, double height, double glyph) = settings.TileSize switch
            {
                TileSize.Small => (112.0, 78.0, 32.0),
                TileSize.Large => (204.0, 144.0, 52.0),
                _ => (148.0, 104.0, 42.0)
            };
            Resources["Lc.TileWidth"] = width;
            Resources["Lc.TilePictureHeight"] = height;
            Resources["Lc.TileGlyphSize"] = glyph;
        }
        private void Preferences_Applied(string setting)
        {
            if (Model == null)
                return;
            if (setting is nameof(GuiSettings.Theme) or nameof(GuiSettings.Accent) or nameof(GuiSettings.Density))
            {
                if (Application.Current != null)
                    Appearance.Apply(Application.Current, Model.Settings);
            }
            else
                ApplyPreferences();
        }
        /// <summary>Open the settings, or bring them forward when they are already open.</summary>
        public SettingsWindow? ShowSettings()
        {
            if (Model == null)
                return null;
            if (_settingsWindow != null)
            {
                _settingsWindow.Activate();
                return _settingsWindow;
            }
            SettingsWindow settings = new(Model.Preferences);
            _settingsWindow = settings;
            settings.Closed += (_, _) => _settingsWindow = null;
            settings.Show(this);
            return settings;
        }
        private void Model_Launched(bool showsOutput)
        {
            // A command whose output is streamed here needs the window to show it.
            if (Model == null || showsOutput)
                return;
            if (Model.Settings.AfterLaunch == AfterLaunch.Minimize)
                WindowState = WindowState.Minimized;
            else if (Model.Settings.AfterLaunch == AfterLaunch.Close)
                Close();
        }
        /// <summary>Wait for typing to pause before looking at the disk again, so a path typed letter by letter is not resolved at every letter.</summary>
        private async Task DebouncePreviewAsync()
        {
            _previewVersion++;
            int version = _previewVersion;
            await Task.Delay(200);
            if (version == _previewVersion)
                await RefreshPreviewAsync();
        }
        /// <summary>Rebuild the large preview for the draft's current target; a newer request cancels an older one still loading.</summary>
        public async Task RefreshPreviewAsync()
        {
            if (Model == null)
                return;
            _previewCancellation?.Cancel();
            CancellationTokenSource cancellation = new();
            _previewCancellation = cancellation;
            string target = Model.DraftTarget;
            if (string.IsNullOrWhiteSpace(target) || target == "!" || target == "!?")
            {
                PreviewHost.Content = PreviewBuilder.Empty().Content;
                PreviewCaption.Text = string.Empty;
                Model.DraftInfo = null;
                return;
            }
            try
            {
                TargetInfo info = await Task.Run(() => TargetInfo.Resolve(target), cancellation.Token);
                if (cancellation.IsCancellationRequested)
                    return;
                Model.DraftInfo = info;
                if (PreviewHost.Content == null || PreviewCaption.Text?.Length == 0)
                    PreviewHost.Content = PreviewBuilder.CenteredText("Loading");
                Preview preview = await PreviewBuilder.BuildAsync(info, Model.Thumbnails, cancellation.Token);
                if (cancellation.IsCancellationRequested)
                    return;
                PreviewHost.Content = preview.Content;
                PreviewCaption.Text = preview.Caption;
            }
            catch (OperationCanceledException)
            {
                // A newer preview replaced this one.
            }
            catch (Exception exception)
            {
                PreviewHost.Content = PreviewBuilder.CenteredText("No preview");
                PreviewCaption.Text = exception.Message;
            }
        }
        #endregion

        #region Keyboard
        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (Model == null)
                return;
            bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
            if (control && e.Key == Key.F)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (control && e.Key == Key.N)
            {
                _ = BeginNewAsync();
                e.Handled = true;
            }
            else if (control && e.Key == Key.S)
            {
                Save();
                e.Handled = true;
            }
            else if (control && e.Key == Key.OemComma)
            {
                ShowSettings();
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                Model.ReloadFromDisk(true);
                e.Handled = true;
            }
        }
        private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (Model == null)
                return;
            if (e.Key == Key.Enter)
            {
                EntryViewModel? candidate = Model.LaunchCandidate();
                if (candidate != null)
                {
                    if (!ReferenceEquals(candidate, Model.SelectedEntry) && !Model.IsDirty)
                        Model.Select(candidate);
                    if (ReferenceEquals(candidate, Model.SelectedEntry))
                        Model.Launch(false);
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !string.IsNullOrEmpty(Model.SearchText))
            {
                Model.SearchText = string.Empty;
                e.Handled = true;
            }
            else if (e.Key == Key.Down && Model.Entries.Count != 0)
            {
                if (Model.SelectedEntry == null || !Model.Entries.Contains(Model.SelectedEntry))
                    Model.SelectedEntry = Model.Entries[0];
                EntryList.ContainerFromItem(Model.SelectedEntry!)?.Focus();
                e.Handled = true;
            }
        }
        private void EntryList_KeyDown(object? sender, KeyEventArgs e)
        {
            if (Model?.SelectedEntry == null)
                return;
            if (e.Key == Key.Enter)
            {
                Model.Launch(false);
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                _ = DeleteAsync();
                e.Handled = true;
            }
        }
        private void ArgumentsBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Model != null)
            {
                Model.Launch(false);
                e.Handled = true;
            }
        }
        private void EntryList_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (Model?.SelectedEntry != null && e.Source is Visual source && source.FindAncestorOfType<ListBoxItem>() != null)
                Model.Launch(false);
        }
        #endregion

        #region Buttons
        private void New_Click(object? sender, RoutedEventArgs e)
            => _ = BeginNewAsync();
        private void Launch_Click(object? sender, RoutedEventArgs e)
            => Model?.Launch(false);
        private void Open_Click(object? sender, RoutedEventArgs e)
            => Model?.Launch(true);
        private void ShowInFolder_Click(object? sender, RoutedEventArgs e)
        {
            string? path = Model?.DraftInfo?.LocalPath;
            if (path == null || Model == null)
                return;
            try
            {
                EntryLauncher.ShowInFolder(path);
                Model.Status = "Shown in folder";
            }
            catch (Exception exception)
            {
                Model.Status = $"Not shown: {exception.Message}";
            }
        }
        private async void CopyTarget_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null || Clipboard == null)
                return;
            await Clipboard.SetTextAsync(Model.DraftTarget);
            Model.Status = "Copied target";
        }
        private void ClearOutput_Click(object? sender, RoutedEventArgs e)
            => Model?.ClearOutput();
        private void Save_Click(object? sender, RoutedEventArgs e)
            => Save();
        private void Revert_Click(object? sender, RoutedEventArgs e)
            => Model?.Revert();
        private void Delete_Click(object? sender, RoutedEventArgs e)
            => _ = DeleteAsync();
        private void Duplicate_Click(object? sender, RoutedEventArgs e)
            => Guard(() => Model?.Duplicate());
        private void MoveUp_Click(object? sender, RoutedEventArgs e)
            => Guard(() => Model?.Move(-1));
        private void MoveDown_Click(object? sender, RoutedEventArgs e)
            => Guard(() => Model?.Move(1));
        private void Reload_Click(object? sender, RoutedEventArgs e)
            => Model?.ReloadFromDisk(true);
        private void Settings_Click(object? sender, RoutedEventArgs e)
            => ShowSettings();
        private async void ChoosePicture_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null)
                return;
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a picture",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Pictures")
                    {
                        Patterns = [.. ThumbnailService.ImageExtensions.Select(extension => "*" + extension)]
                    },
                    FilePickerFileTypes.All
                ]
            });
            string? path = files.Count == 0 ? null : files[0].TryGetLocalPath();
            if (path != null)
                Model.SetPicture(path);
        }
        private void ClearPicture_Click(object? sender, RoutedEventArgs e)
            => Model?.ClearPicture();
        private void OpenInEditor_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null)
                return;
            try
            {
                if (OperatingSystem.IsWindows())
                    Model.ConfigurationPath.OpenWithDefaultProgram(null!);
                else
                    EntryLauncher.OpenWithDesktop(Model.ConfigurationPath);
                Model.Status = "Opened in editor";
            }
            catch (Exception exception)
            {
                Model.Status = $"Not opened: {exception.Message}";
            }
        }
        private void OpenFolder_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null)
                return;
            try
            {
                EntryLauncher.ShowInFolder(Model.ConfigurationPath);
            }
            catch (Exception exception)
            {
                Model.Status = $"Not opened: {exception.Message}";
            }
        }
        private async void BrowseFile_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null)
                return;
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a file",
                AllowMultiple = false
            });
            string? path = files.Count == 0 ? null : files[0].TryGetLocalPath();
            if (path != null)
                ApplyChosenPath(path);
        }
        private async void BrowseFolder_Click(object? sender, RoutedEventArgs e)
        {
            if (Model == null)
                return;
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a folder",
                AllowMultiple = false
            });
            string? path = folders.Count == 0 ? null : folders[0].TryGetLocalPath();
            if (path != null)
                ApplyChosenPath(path);
        }
        private void ApplyChosenPath(string path)
        {
            if (Model == null)
                return;
            Model.DraftIsCommand = false;
            Model.DraftText = path;
            // A new shortcut is named after what it points at, until the person names it.
            if (Model.IsNew && Model.DraftName.Length == 0)
                Model.DraftName = MainViewModel.SuggestName(path);
        }
        #endregion

        #region Flows
        private void Save()
        {
            if (Model == null || !Model.CanSave)
                return;
            Guard(() => Model.Save());
        }
        private async Task BeginNewAsync()
        {
            if (Model == null)
                return;
            if (Model.IsDirty && !await ResolveUnsavedAsync())
                return;
            Model.BeginNew();
            NameBox.Focus();
        }
        /// <summary>Delete the selected shortcut, asking first unless the settings say not to.</summary>
        public async Task DeleteAsync()
        {
            if (Model?.SelectedEntry == null)
                return;
            string name = Model.SelectedEntry.Name;
            if (Model.Settings.ConfirmDelete)
            {
                string? answer = await ChoiceDialog.ShowDestructiveAsync(this, $"Delete {name}?", $"The line for {name} is removed from the configuration file.", "Delete", "Cancel");
                if (answer != "Delete")
                    return;
            }
            Guard(() => Model.Delete());
        }
        private async Task AskBeforeSelectingAsync(EntryViewModel? entry)
        {
            if (Model == null)
                return;
            if (await ResolveUnsavedAsync())
                Model.Select(entry);
        }
        /// <summary>Ask what to do with unsaved changes; whether the caller may go on.</summary>
        private async Task<bool> ResolveUnsavedAsync()
        {
            if (Model == null || !Model.IsDirty)
                return true;
            string title = Model.IsNew ? "Save the new shortcut?" : $"Save changes to {Model.DraftHeading}?";
            string? answer = Model.CanSave
                ? await ChoiceDialog.ShowAsync(this, title, "Your changes are lost if you don't save them.", "Save", "Don't save", "Cancel")
                : await ChoiceDialog.ShowAsync(this, title, "The changes cannot be saved as they are.", "Don't save", "Cancel");
            if (answer == "Save")
            {
                bool saved = false;
                Guard(() => saved = Model.Save());
                return saved;
            }
            if (answer == "Don't save")
            {
                Model.Revert();
                return true;
            }
            return false;
        }
        private async void Window_Closing(object? sender, WindowClosingEventArgs e)
        {
            if (Model == null || _closingConfirmed)
                return;
            Model.Settings.Width = Width;
            Model.Settings.Height = Height;
            Model.Settings.Save();
            if (!Model.IsDirty)
                return;
            e.Cancel = true;
            if (await ResolveUnsavedAsync())
            {
                _closingConfirmed = true;
                Close();
            }
        }
        /// <summary>Run an edit, turning a file that changed underneath it into a status message and a reload.</summary>
        private void Guard(Action action)
        {
            if (Model == null)
                return;
            try
            {
                action();
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Model.Status = $"Not saved: {exception.Message}";
                try
                {
                    Model.ReloadFromDisk(false);
                }
                catch (Exception reloadFailure) when (reloadFailure is IOException or UnauthorizedAccessException)
                {
                    // The file cannot be read right now either; the watcher will bring the list up to date once it can.
                }
            }
        }
        #endregion

        #region Drag and drop
        private void Window_DragOver(object? sender, DragEventArgs e)
        {
#pragma warning disable CS0618 // IDataObject is what DragEventArgs carries in this Avalonia version.
            bool acceptable = e.Data.Contains(DataFormats.Files) || e.Data.Contains(DataFormats.Text);
#pragma warning restore CS0618
            e.DragEffects = acceptable ? DragDropEffects.Copy : DragDropEffects.None;
            DropOverlay.IsVisible = acceptable;
        }
        private void Window_DragLeave(object? sender, DragEventArgs e)
            => DropOverlay.IsVisible = false;
        private void Window_Drop(object? sender, DragEventArgs e)
        {
            DropOverlay.IsVisible = false;
            if (Model == null)
                return;
            List<string> targets = [];
#pragma warning disable CS0618
            IEnumerable<IStorageItem>? items = e.Data.GetFiles();
            if (items != null)
            {
                foreach (IStorageItem item in items)
                {
                    string? path = item.TryGetLocalPath();
                    if (path != null)
                        targets.Add(path);
                }
            }
            if (targets.Count == 0 && e.Data.GetText() is string text)
            {
                foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (Uri.TryCreate(line, UriKind.Absolute, out Uri? url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
                        targets.Add(line);
                    else if (Directory.Exists(line) || File.Exists(line))
                        targets.Add(line);
                }
            }
#pragma warning restore CS0618
            if (targets.Count == 0)
            {
                Model.Status = "Nothing to add";
                return;
            }
            if (Model.IsDirty)
            {
                Model.Status = "Save or revert the current changes first";
                return;
            }
            Guard(() => Model.AddTargets(targets));
        }
        #endregion
    }
}
