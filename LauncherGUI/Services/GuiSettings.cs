using System.Text.Json;
using System.Text.Json.Serialization;

namespace LauncherGUI.Services
{
    public enum EntryView
    {
        List,
        Tiles
    }

    /// <summary>The GUI's own preferences. They live in local application data, apart from the shared configuration file, so lc never sees them.</summary>
    public sealed class GuiSettings
    {
        public EntryView View { get; set; } = EntryView.List;
        /// <summary>Whether websites' pictures and titles are fetched for their previews.</summary>
        public bool WebPreviews { get; set; } = true;
        public double Width { get; set; } = 1100;
        public double Height { get; set; } = 700;
        /// <summary>Where these preferences are kept; the default file unless they were loaded from another.</summary>
        [JsonIgnore]
        public string? StoragePath { get; set; }

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Launcher");
        public static string FilePath => Path.Combine(Folder, "GUI.json");

        public static GuiSettings Load(string? path = null)
        {
            try
            {
                string file = path ?? FilePath;
                if (File.Exists(file))
                {
                    GuiSettings? loaded = JsonSerializer.Deserialize(File.ReadAllText(file), GuiSettingsJson.Default.GuiSettings);
                    if (loaded != null)
                    {
                        loaded.StoragePath = path;
                        return loaded;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                // Unreadable preferences fall back to the defaults rather than stopping the program.
            }
            return new GuiSettings
            {
                StoragePath = path
            };
        }
        public void Save()
        {
            try
            {
                string file = StoragePath ?? FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, JsonSerializer.Serialize(this, GuiSettingsJson.Default.GuiSettings));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Preferences are a convenience; failing to keep them is not worth interrupting anybody for.
            }
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
    [JsonSerializable(typeof(GuiSettings))]
    internal sealed partial class GuiSettingsJson : JsonSerializerContext;
}
