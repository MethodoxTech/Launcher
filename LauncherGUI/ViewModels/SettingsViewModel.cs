using Avalonia.Media;
using LauncherGUI.Services;

namespace LauncherGUI.ViewModels
{
    /// <summary>One accent colour in the settings, chosen by clicking it.</summary>
    public sealed class SwatchViewModel : ObservableObject
    {
        public SwatchViewModel(SettingsViewModel owner, AccentSwatch swatch)
        {
            _owner = owner;
            Name = swatch.Name;
            Hex = swatch.Hex;
            Brush = new SolidColorBrush(Color.Parse(swatch.Hex));
        }

        private readonly SettingsViewModel _owner;
        public string Name { get; }
        public string Hex { get; }
        public IBrush Brush { get; }
        public bool IsSelected
        {
            get => string.Equals(_owner.Settings.Accent, Hex, StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                    _owner.AccentText = Hex;
            }
        }
        internal void Refresh()
            => Raise(nameof(IsSelected));
    }

    /// <summary>
    /// The settings window's state over <see cref="GuiSettings"/>. Every change is saved at once and announced through <see cref="Applied"/> with the setting's name, so the windows can show it without a separate Apply step.
    /// </summary>
    public sealed class SettingsViewModel : ObservableObject
    {
        public SettingsViewModel(GuiSettings settings)
        {
            Settings = settings;
            _accentText = settings.Accent;
            Swatches = [.. Appearance.Swatches.Select(swatch => new SwatchViewModel(this, swatch))];
        }

        #region Properties
        public GuiSettings Settings { get; }
        /// <summary>Raised after a setting changed and was saved, with the name of the property that changed.</summary>
        public event Action<string>? Applied;
        public IReadOnlyList<SwatchViewModel> Swatches { get; }
        #endregion

        #region Appearance
        public int ThemeIndex
        {
            get => (int)Settings.Theme;
            set => Change(() => Settings.Theme = (ThemeChoice)value, (int)Settings.Theme != value);
        }
        private string _accentText;
        /// <summary>The accent as typed; it takes effect once it reads as a #RRGGBB colour.</summary>
        public string AccentText
        {
            get => _accentText;
            set
            {
                if (!Set(ref _accentText, value ?? string.Empty))
                    return;
                Raise(nameof(AccentError));
                if (!Appearance.TryParseAccent(_accentText, out Color color))
                    return;
                string hex = Appearance.ToHex(color);
                if (string.Equals(hex, Settings.Accent, StringComparison.OrdinalIgnoreCase))
                    return;
                Change(() => Settings.Accent = hex, true, nameof(Settings.Accent));
                foreach (SwatchViewModel swatch in Swatches)
                    swatch.Refresh();
                Raise(nameof(AccentBrush));
            }
        }
        public bool AccentError => _accentText.Length != 0 && !Appearance.TryParseAccent(_accentText, out _);
        public IBrush AccentBrush => new SolidColorBrush(Appearance.AccentOf(Settings));
        public int DensityIndex
        {
            get => (int)Settings.Density;
            set => Change(() => Settings.Density = (Density)value, (int)Settings.Density != value);
        }
        public int ZoomIndex
        {
            get
            {
                int index = Appearance.ZoomLevels.ToList().IndexOf(Settings.Zoom);
                return index < 0 ? 1 : index;
            }
            set
            {
                if (value < 0 || value >= Appearance.ZoomLevels.Count)
                    return;
                Change(() => Settings.Zoom = Appearance.ZoomLevels[value], Settings.Zoom != Appearance.ZoomLevels[value]);
            }
        }
        #endregion

        #region Shortcuts
        public bool ShowTargets
        {
            get => Settings.ShowTargets;
            set => Change(() => Settings.ShowTargets = value, Settings.ShowTargets != value);
        }
        public int TileSizeIndex
        {
            get => (int)Settings.TileSize;
            set => Change(() => Settings.TileSize = (TileSize)value, (int)Settings.TileSize != value);
        }
        public int OrderIndex
        {
            get => (int)Settings.Order;
            set => Change(() => Settings.Order = (EntryOrder)value, (int)Settings.Order != value);
        }
        public bool WebPreviews
        {
            get => Settings.WebPreviews;
            set => Change(() => Settings.WebPreviews = value, Settings.WebPreviews != value);
        }
        #endregion

        #region Behaviour
        public int AfterLaunchIndex
        {
            get => (int)Settings.AfterLaunch;
            set => Change(() => Settings.AfterLaunch = (AfterLaunch)value, (int)Settings.AfterLaunch != value);
        }
        public bool ConfirmDelete
        {
            get => Settings.ConfirmDelete;
            set => Change(() => Settings.ConfirmDelete = value, Settings.ConfirmDelete != value);
        }
        public bool AlwaysOnTop
        {
            get => Settings.AlwaysOnTop;
            set => Change(() => Settings.AlwaysOnTop = value, Settings.AlwaysOnTop != value);
        }
        #endregion

        #region Methods
        /// <summary>Put every setting in this window back to its default; window size, view and chosen pictures are kept.</summary>
        public void Reset()
        {
            GuiSettings defaults = new();
            ThemeIndex = (int)defaults.Theme;
            AccentText = defaults.Accent;
            DensityIndex = (int)defaults.Density;
            ZoomIndex = Appearance.ZoomLevels.ToList().IndexOf(defaults.Zoom);
            ShowTargets = defaults.ShowTargets;
            TileSizeIndex = (int)defaults.TileSize;
            OrderIndex = (int)defaults.Order;
            WebPreviews = defaults.WebPreviews;
            AfterLaunchIndex = (int)defaults.AfterLaunch;
            ConfirmDelete = defaults.ConfirmDelete;
            AlwaysOnTop = defaults.AlwaysOnTop;
        }

        private void Change(Action apply, bool changed, string? settingName = null, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            if (!changed)
                return;
            apply();
            Settings.Save();
            Raise(propertyName);
            Applied?.Invoke(settingName ?? SettingNameOf(propertyName));
        }

        /// <summary>The <see cref="GuiSettings"/> property behind one of these properties, which is what listeners compare against.</summary>
        private static string SettingNameOf(string? propertyName)
            => propertyName switch
            {
                nameof(ThemeIndex) => nameof(GuiSettings.Theme),
                nameof(DensityIndex) => nameof(GuiSettings.Density),
                nameof(ZoomIndex) => nameof(GuiSettings.Zoom),
                nameof(TileSizeIndex) => nameof(GuiSettings.TileSize),
                nameof(OrderIndex) => nameof(GuiSettings.Order),
                nameof(AfterLaunchIndex) => nameof(GuiSettings.AfterLaunch),
                _ => propertyName ?? string.Empty
            };
        #endregion
    }
}
