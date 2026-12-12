using Launcher.Shared;

namespace LauncherGUI.Services
{
    /// <summary>Identifies an entry across reloads of the file: its name, and which definition of that name it is, counting from zero.</summary>
    public sealed record EntryKey(string Name, int Occurrence);

    /// <summary>
    /// The configuration file as the GUI holds it. Every change is made against what is on disk at that moment and written straight back, so that lc, Big White Dot and a text editor can change the same file between two of the GUI's edits without either side losing anything.
    /// </summary>
    public sealed class ConfigurationStore : IDisposable
    {
        #region Construction
        public ConfigurationStore(string path)
        {
            FilePath = Path.GetFullPath(path);
            string? folder = Path.GetDirectoryName(FilePath);
            if (folder != null)
                Directory.CreateDirectory(folder);
            if (!File.Exists(FilePath))
                File.WriteAllText(FilePath, LauncherCore.DefaultConfiguration);
            Document = ConfigurationDocument.Load(FilePath);
            _lastText = Document.Serialize();
        }
        #endregion

        #region Properties
        public string FilePath { get; }
        public ConfigurationDocument Document { get; private set; }
        /// <summary>Raised on a thread-pool thread when the file changed on disk and the change was not this store's own.</summary>
        public event EventHandler? ChangedOnDisk;
        private string _lastText;
        private FileSystemWatcher? _watcher;
        private Timer? _debounce;
        private readonly object _lock = new();
        #endregion

        #region Methods
        /// <summary>Read the file again; whether it differed from what was held.</summary>
        public bool Reload()
        {
            lock (_lock)
            {
                ConfigurationDocument fresh = LoadWithRetry();
                string text = fresh.Serialize();
                bool changed = text != _lastText;
                Document = fresh;
                _lastText = text;
                return changed;
            }
        }
        /// <summary>Apply <paramref name="change"/> to the file as it is on disk now and save it.</summary>
        public T Mutate<T>(Func<ConfigurationDocument, T> change)
        {
            lock (_lock)
            {
                ConfigurationDocument fresh = LoadWithRetry();
                T result = change(fresh);
                fresh.Save(FilePath);
                Document = fresh;
                _lastText = fresh.Serialize();
                return result;
            }
        }
        /// <summary>The line in <paramref name="document"/> that <paramref name="key"/> names, or an explanation of why it is gone.</summary>
        public static ConfigurationLine Find(ConfigurationDocument document, EntryKey key)
        {
            ConfigurationLine? line = document.FindEntry(key.Name, key.Occurrence);
            if (line == null)
                throw new InvalidOperationException($"\"{key.Name}\" is no longer in the file; it was changed elsewhere.");
            return line;
        }
        public static EntryKey KeyOf(ConfigurationDocument document, ConfigurationLine line)
            => new(line.Name, document.OccurrenceOf(line));
        /// <summary>Start raising <see cref="ChangedOnDisk"/>.</summary>
        public void Watch()
        {
            if (_watcher != null)
                return;
            string folder = Path.GetDirectoryName(FilePath)!;
            _watcher = new FileSystemWatcher(folder, Path.GetFileName(FilePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnFileEvent;
            _watcher.Created += OnFileEvent;
            _watcher.Renamed += OnFileEvent;
            _debounce = new Timer(_ => CheckDisk(), null, Timeout.Infinite, Timeout.Infinite);
        }
        private void OnFileEvent(object sender, FileSystemEventArgs e)
        {
            // Editors and our own save write in several steps; wait for the burst to settle before reading.
            _debounce?.Change(250, Timeout.Infinite);
        }
        private void CheckDisk()
        {
            try
            {
                string text;
                lock (_lock)
                    text = LoadWithRetry().Serialize();
                if (text != _lastText)
                    ChangedOnDisk?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The file is mid-write or briefly locked; the next event will look again.
            }
        }
        private ConfigurationDocument LoadWithRetry()
        {
            if (!File.Exists(FilePath))
                File.WriteAllText(FilePath, LauncherCore.DefaultConfiguration);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return ConfigurationDocument.Load(FilePath);
                }
                catch (IOException) when (attempt < 5)
                {
                    // An editor may hold the file for a moment while it saves.
                    Thread.Sleep(40);
                }
            }
        }
        public void Dispose()
        {
            _watcher?.Dispose();
            _debounce?.Dispose();
        }
        #endregion
    }
}
