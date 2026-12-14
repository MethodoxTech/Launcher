using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace LauncherGUI.Services
{
    /// <summary>A named accent colour offered in the settings.</summary>
    public sealed record AccentSwatch(string Name, string Hex);

    /// <summary>
    /// Puts the appearance settings into the running application: light or dark, the accent colour and its derived shades, and the density's paddings and row sizes. The Launcher theme (Themes/*.axaml) reads all of them as dynamic resources, so a change shows at once in every window. Zoom, tile size and keep-on-top belong to a window and are applied there.
    /// </summary>
    public static class Appearance
    {
        #region Choices
        public const string DefaultAccent = "#2F6FEB";
        public static readonly IReadOnlyList<AccentSwatch> Swatches =
        [
            new("Blue", "#2F6FEB"),
            new("Indigo", "#5B5BD6"),
            new("Violet", "#8E4EC6"),
            new("Pink", "#D6409F"),
            new("Red", "#DC3E42"),
            new("Orange", "#E2690C"),
            new("Green", "#2B9A5A"),
            new("Teal", "#12A594"),
            new("Graphite", "#687076")
        ];
        public static readonly IReadOnlyList<int> ZoomLevels = [90, 100, 115, 130];
        #endregion

        #region Applying
        public static void Apply(Application application, GuiSettings settings)
        {
            application.RequestedThemeVariant = settings.Theme switch
            {
                ThemeChoice.Light => ThemeVariant.Light,
                ThemeChoice.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };

            Color accent = AccentOf(settings);
            IResourceDictionary resources = application.Resources;
            resources.ThemeDictionaries[ThemeVariant.Light] = AccentResources(accent, false);
            resources.ThemeDictionaries[ThemeVariant.Dark] = AccentResources(accent, true);

            bool compact = settings.Density == Density.Compact;
            resources["Lc.ButtonPadding"] = compact ? new Thickness(10, 3) : new Thickness(12, 6);
            resources["Lc.IconButtonPadding"] = compact ? new Thickness(6, 4) : new Thickness(8, 7);
            resources["Lc.InputPadding"] = compact ? new Thickness(8, 3) : new Thickness(9, 6);
            resources["Lc.MenuItemPadding"] = compact ? new Thickness(10, 4) : new Thickness(10, 6);
            resources["Lc.ListRowHeight"] = compact ? 32.0 : 46.0;
            resources["Lc.ListPictureSize"] = compact ? 24.0 : 36.0;
            resources["Lc.ListGlyphSize"] = compact ? 17.0 : 24.0;
        }

        /// <summary>The accent brushes for one theme variant: the colour itself for fills, lighter and darker shades for hover and press, a translucent tint for selection, text that stays readable on it, and a version of it readable as text on that variant's background. The window, inset and (in dark) card, button and field colours are also mixed with a few percent of the accent, so the neutrals carry its hue instead of reading as plain grey.</summary>
        private static ResourceDictionary AccentResources(Color accent, bool dark)
        {
            double luminance = Luminance(accent);
            Color text = accent;
            if (dark && luminance < 0.3)
                text = Mix(accent, Colors.White, 0.35);
            else if (!dark && luminance > 0.4)
                text = Mix(accent, Colors.Black, 0.35);
            return new ResourceDictionary
            {
                ["Lc.AccentBrush"] = new SolidColorBrush(accent),
                ["Lc.AccentHoverBrush"] = new SolidColorBrush(Mix(accent, Colors.White, 0.1)),
                ["Lc.AccentPressedBrush"] = new SolidColorBrush(Mix(accent, Colors.Black, 0.12)),
                ["Lc.OnAccentBrush"] = new SolidColorBrush(luminance > 0.55 ? Color.Parse("#15181C") : Colors.White),
                ["Lc.AccentSoftBrush"] = new SolidColorBrush(WithAlpha(accent, dark ? (byte)0x42 : (byte)0x38)),
                ["Lc.AccentSoftHoverBrush"] = new SolidColorBrush(WithAlpha(accent, dark ? (byte)0x58 : (byte)0x4A)),
                ["Lc.AccentTextBrush"] = new SolidColorBrush(text),
                ["Lc.SelectionBrush"] = new SolidColorBrush(WithAlpha(accent, 0x66)),
                // Neutrals carry a trace of the accent, so the greys belong to the chosen colour instead of being dead grey.
                ["Lc.WindowBrush"] = new SolidColorBrush(Mix(Color.Parse(dark ? "#101216" : "#F0F2F5"), accent, 0.05)),
                ["Lc.SunkenBrush"] = new SolidColorBrush(Mix(Color.Parse(dark ? "#131519" : "#F1F3F6"), accent, 0.05)),
                ["Lc.SurfaceBrush"] = new SolidColorBrush(dark ? Mix(Color.Parse("#1A1D23"), accent, 0.04) : Colors.White),
                // In dark, buttons and fields take the same trace, or they read as cool grey on a window warmed by an orange accent.
                ["Lc.ControlBrush"] = new SolidColorBrush(dark ? Mix(Color.Parse("#262A33"), accent, 0.04) : Colors.White),
                ["Lc.InputBrush"] = new SolidColorBrush(dark ? Mix(Color.Parse("#15181D"), accent, 0.04) : Colors.White)
            };
        }
        #endregion

        #region Colours
        /// <summary>The settings' accent colour, or the default when it is not a #RRGGBB colour.</summary>
        public static Color AccentOf(GuiSettings settings)
            => TryParseAccent(settings.Accent, out Color color) ? color : Color.Parse(DefaultAccent);

        /// <summary>Read a colour typed as RRGGBB or #RRGGBB; nothing else counts, so that a half-typed value is not taken for a colour.</summary>
        public static bool TryParseAccent(string? text, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string trimmed = text.Trim();
            if (!trimmed.StartsWith('#'))
                trimmed = "#" + trimmed;
            if (trimmed.Length != 7)
                return false;
            return Color.TryParse(trimmed, out color);
        }

        public static string ToHex(Color color)
            => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        /// <summary>Relative luminance as WCAG defines it, from 0 for black to 1 for white.</summary>
        public static double Luminance(Color color)
        {
            double red = Linear(color.R);
            double green = Linear(color.G);
            double blue = Linear(color.B);
            return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
        }

        private static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        private static Color Mix(Color color, Color with, double amount)
        {
            byte red = (byte)Math.Round(color.R + (with.R - color.R) * amount);
            byte green = (byte)Math.Round(color.G + (with.G - color.G) * amount);
            byte blue = (byte)Math.Round(color.B + (with.B - color.B) * amount);
            return Color.FromRgb(red, green, blue);
        }

        private static Color WithAlpha(Color color, byte alpha)
            => Color.FromArgb(alpha, color.R, color.G, color.B);
        #endregion
    }
}
