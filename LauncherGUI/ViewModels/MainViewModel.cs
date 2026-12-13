using Launcher.Shared;
using LauncherGUI.Services;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherGUI.ViewModels
{
    /// <summary>
    /// The window's state: the shortcuts in file order, the search over them, and the draft being edited. Every edit goes through <see cref="ConfigurationStore.Mutate{T}"/>, so the file on disk is always what the list shows.
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        #region Construction
        public MainViewModel(ConfigurationStore store, ThumbnailService thumbnails, GuiSettings settings, Action<Action> post)
        {
            Store = store;
            Thumbnails = thumbnails;
            Settings = settings;
            _post = post;
            _isTiles = settings.View == EntryView.Tiles;
            thumbnails.WebPreviews = settings.WebPreviews;
            Rebuild(null, false);
        }
        #endregion

        #region Services
        public ConfigurationStore Store { get; }
        public ThumbnailService Thumbnails { get; }
        public GuiSettings Settings { get; }
        private readonly Action<Action> _post;
        #endregion

        #region Entries
        private List<EntryViewModel> _all = [];
        public IReadOnlyList<EntryViewModel> AllEntries => _all;
        public ObservableCollection<EntryViewModel> Entries { get; } = [];
        public string ConfigurationPath => Store.FilePath;

        private string _searchText = string.Empty;
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (!Set(ref _searchText, value))
                    return;
                ApplyFilter();
                // Searching is how a launcher is used: show the best match straight away, unless that would throw away an edit.
                if (_searchText.Length != 0 && !IsDirty && Entries.Count != 0 && (_selectedEntry == null || !Entries.Contains(_selectedEntry)))
                    Select(Entries[0]);
            }
        }
        public bool IsEmpty => _all.Count == 0;
        public bool NoMatches => _all.Count != 0 && Entries.Count == 0;
        public string CountLabel => Entries.Count == _all.Count ? Plural(_all.Count, "shortcut") : $"{Entries.Count} of {_all.Count}";

        private bool _isTiles;
        public bool IsTiles
        {
            get => _isTiles;
            set
            {
                if (!Set(ref _isTiles, value))
                    return;
                Settings.View = value ? EntryView.Tiles : EntryView.List;
                Settings.Save();
                Raise(nameof(IsList));
                RequestAllPictures();
            }
        }
        public bool IsList
        {
            get => !_isTiles;
            set => IsTiles = !value;
        }
        public int PictureSize => _isTiles ? 192 : 64;

        public bool WebPreviews
        {
            get => Settings.WebPreviews;
            set
            {
                if (Settings.WebPreviews == value)
                    return;
                Settings.WebPreviews = value;
                Settings.Save();
                Thumbnails.WebPreviews = value;
                Thumbnails.Clear();
                Raise();
                foreach (EntryViewModel entry in _all)
                {
                    entry.Thumbnail = null;
                    entry.ThumbnailSize = 0;
                }
                RequestAllPictures();
            }
        }

        private IReadOnlyList<ConfigurationProblem> _problems = [];
        public IReadOnlyList<ConfigurationProblem> Problems => _problems;
        public bool HasProblems => _problems.Count != 0;
        public string ProblemSummary => _problems.Count switch
        {
            0 => string.Empty,
            1 => _problems[0].Message,
            _ => $"{_problems.Count} problems. {_problems[0].Message}"
        };
        public string ProblemDetails => string.Join(Environment.NewLine, _problems.Select(problem => problem.Message));
        #endregion

        #region Selection
        private EntryViewModel? _selectedEntry;
        private bool _suppressSelection;
        /// <summary>Raised instead of changing the selection when the draft has unsaved changes; the window asks what to do and calls <see cref="Select"/>.</summary>
        public event Action<EntryViewModel?>? SelectionChangeRequested;
        public EntryViewModel? SelectedEntry
        {
            get => _selectedEntry;
            set
            {
                if (_suppressSelection || ReferenceEquals(value, _selectedEntry))
                    return;
                if (IsDirty)
                {
                    SelectionChangeRequested?.Invoke(value);
                    // Put the list's selection back until the person has decided.
                    _post(() => Raise(nameof(SelectedEntry)));
                    return;
                }
                Select(value);
            }
        }
        /// <summary>Select <paramref name="entry"/> and load it into the draft, discarding unsaved changes.</summary>
        public void Select(EntryViewModel? entry)
        {
            _selectedEntry = entry;
            _isNew = false;
            Raise(nameof(SelectedEntry));
            LoadDraft(entry?.Target ?? string.Empty, entry?.Name ?? string.Empty);
        }
        #endregion

        #region Draft
        private bool _isNew;
        public bool IsNew => _isNew;
        public bool HasDraft => _isNew || _selectedEntry != null;
        public string DraftHeading => _isNew ? "New shortcut" : _selectedEntry?.Name ?? string.Empty;

        private string _draftName = string.Empty;
        public string DraftName
        {
            get => _draftName;
            set
            {
                if (Set(ref _draftName, value ?? string.Empty))
                    DraftChanged(false);
            }
        }
        private string _draftText = string.Empty;
        /// <summary>The path, address or command line, without the "!" or "!?" that makes it a command.</summary>
        public string DraftText
        {
            get => _draftText;
            set
            {
                if (Set(ref _draftText, value ?? string.Empty))
                    DraftChanged(true);
            }
        }
        private bool _draftIsCommand;
        public bool DraftIsCommand
        {
            get => _draftIsCommand;
            set
            {
                if (!Set(ref _draftIsCommand, value))
                    return;
                Raise(nameof(DraftIsPath));
                Raise(nameof(ShowsArguments));
                DraftChanged(true);
            }
        }
        public bool DraftIsPath
        {
            get => !_draftIsCommand;
            set => DraftIsCommand = !value;
        }
        private bool _draftShowOutput;
        public bool DraftShowOutput
        {
            get => _draftShowOutput;
            set
            {
                if (Set(ref _draftShowOutput, value))
                    DraftChanged(true);
            }
        }
        /// <summary>The target as it will be written to the file.</summary>
        public string DraftTarget => _draftIsCommand ? (_draftShowOutput ? "!?" : "!") + _draftText : _draftText;
        /// <summary>Raised when the draft's target changes, so the preview can follow it.</summary>
        public event Action? DraftTargetChanged;

        private string _savedName = string.Empty;
        private string _savedTarget = string.Empty;
        public bool IsDirty => _isNew ? (_draftName.Length != 0 || _draftText.Length != 0) : HasDraft && (_draftName != _savedName || DraftTarget != _savedTarget);
        public string? NameError
        {
            get
            {
                if (!HasDraft)
                    return null;
                string? problem = ConfigurationDocument.ValidateName(_draftName);
                if (problem != null)
                    return _draftName.Length == 0 && !IsDirty ? null : problem;
                bool taken = _all.Any(entry => entry.Name == _draftName && (_isNew || !ReferenceEquals(entry, _selectedEntry)));
                return taken ? $"Another shortcut is already called \"{_draftName}\"." : null;
            }
        }
        public string? TargetError
        {
            get
            {
                if (!HasDraft || (_draftText.Length == 0 && !IsDirty))
                    return null;
                if (_draftIsCommand && string.IsNullOrWhiteSpace(_draftText))
                    return "A command is required.";
                return ConfigurationDocument.ValidateTarget(DraftTarget);
            }
        }
        public bool HasNameError => NameError != null;
        public bool HasTargetError => TargetError != null;
        public bool CanSave => HasDraft && IsDirty && ConfigurationDocument.ValidateName(_draftName) == null && NameError == null && ConfigurationDocument.ValidateTarget(DraftTarget) == null && TargetError == null;
        public bool HasWarning => TargetWarning != null && !HasTargetError;
        public bool HasSpaceInName => _draftName.Contains(' ') && !HasNameError;

        private TargetInfo? _draftInfo;
        /// <summary>The draft's target as looked at on disk, set by the preview once it has resolved it.</summary>
        public TargetInfo? DraftInfo
        {
            get => _draftInfo;
            set
            {
                if (!Set(ref _draftInfo, value))
                    return;
                Raise(nameof(TargetWarning));
                Raise(nameof(HasWarning));
                Raise(nameof(CanShowInFolder));
            }
        }
        public string? TargetWarning
        {
            get
            {
                if (_draftInfo == null || _draftInfo.Target != DraftTarget || DraftTarget.Length == 0)
                    return null;
                if (_draftInfo.Kind == TargetKind.Missing)
                    return "Not found on this computer.";
                if (_draftInfo.Kind == TargetKind.Command && _draftInfo.ProgramPath == null)
                    return $"\"{_draftInfo.Program}\" is not found on PATH.";
                return null;
            }
        }
        /// <summary>Only for a program: for a file or a folder, Launch already shows it in its folder, as lc does.</summary>
        public bool CanShowInFolder => _draftInfo != null && _draftInfo.Target == DraftTarget && _draftInfo.Kind == TargetKind.Program;
        /// <summary>Opening with the default program differs from launching for everything but a command, which runs either way.</summary>
        public bool CanOpen => CanLaunch && !_draftIsCommand;
        public string LaunchTip => Divooka.Core.Helpers.LaunchOption.GetShortcutType(DraftTarget) switch
        {
            Divooka.Core.Helpers.LaunchType.DiskLocation => "Show it in its folder, as lc does (Enter)",
            Divooka.Core.Helpers.LaunchType.URL => "Open in the browser, as lc does (Enter)",
            Divooka.Core.Helpers.LaunchType.Verbatim => "Run the command, as lc does (Enter)",
            _ => "Start the program, as lc does (Enter)"
        };
        public bool ShowsSelectHint => !HasDraft && !IsEmpty;
        public bool CanMoveUp => !_isNew && _selectedEntry != null && _all.IndexOf(_selectedEntry) > 0;
        public bool CanMoveDown => !_isNew && _selectedEntry != null && _all.IndexOf(_selectedEntry) >= 0 && _all.IndexOf(_selectedEntry) < _all.Count - 1;
        public bool CanLaunch => HasDraft && DraftTarget.Length != 0 && ConfigurationDocument.ValidateTarget(DraftTarget) == null;
        /// <summary>Arguments reach only a program; lc passes nothing on to a folder, a file, a website or a command.</summary>
        public bool ShowsArguments => !_draftIsCommand && Divooka.Core.Helpers.LaunchOption.GetShortcutType(DraftTarget) == Divooka.Core.Helpers.LaunchType.Executable;

        private string _arguments = string.Empty;
        public string Arguments
        {
            get => _arguments;
            set => Set(ref _arguments, value ?? string.Empty);
        }

        private void LoadDraft(string target, string name)
        {
            _savedName = name;
            _savedTarget = target;
            _draftName = name;
            _arguments = string.Empty;
            if (target.StartsWith("!?"))
            {
                _draftIsCommand = true;
                _draftShowOutput = true;
                _draftText = target[2..];
            }
            else if (target.StartsWith('!'))
            {
                _draftIsCommand = true;
                _draftShowOutput = false;
                _draftText = target[1..];
            }
            else
            {
                _draftIsCommand = false;
                _draftShowOutput = false;
                _draftText = target;
            }
            _draftInfo = _selectedEntry?.Info;
            Raise(nameof(DraftName));
            Raise(nameof(DraftText));
            Raise(nameof(DraftIsCommand));
            Raise(nameof(DraftIsPath));
            Raise(nameof(DraftShowOutput));
            Raise(nameof(Arguments));
            Raise(nameof(HasDraft));
            Raise(nameof(ShowsSelectHint));
            Raise(nameof(IsNew));
            Raise(nameof(DraftHeading));
            Raise(nameof(DraftInfo));
            DraftChanged(true);
        }
        private void DraftChanged(bool targetChanged)
        {
            Raise(nameof(IsDirty));
            Raise(nameof(NameError));
            Raise(nameof(HasNameError));
            Raise(nameof(TargetError));
            Raise(nameof(HasTargetError));
            Raise(nameof(CanSave));
            Raise(nameof(CanLaunch));
            Raise(nameof(CanMoveUp));
            Raise(nameof(CanMoveDown));
            Raise(nameof(HasSpaceInName));
            Raise(nameof(ShowsArguments));
            Raise(nameof(TargetWarning));
            Raise(nameof(HasWarning));
            Raise(nameof(CanShowInFolder));
            Raise(nameof(CanOpen));
            Raise(nameof(LaunchTip));
            Raise(nameof(ShowsSelectHint));
            if (targetChanged)
                DraftTargetChanged?.Invoke();
        }
        #endregion

        #region Status and output
        private string _status = string.Empty;
        public string Status
        {
            get => _status;
            set => Set(ref _status, value);
        }
        private readonly StringBuilder _output = new();
        public string Output => _output.ToString();
        private bool _hasOutput;
        public bool HasOutput
        {
            get => _hasOutput;
            private set => Set(ref _hasOutput, value);
        }
        public void AppendOutput(string line)
        {
            _output.AppendLine(line);
            // Keep the panel responsive when a command prints without end.
            if (_output.Length > 200_000)
                _output.Remove(0, _output.Length - 150_000);
            HasOutput = true;
            Raise(nameof(Output));
        }
        public void ClearOutput()
        {
            _output.Clear();
            HasOutput = false;
            Raise(nameof(Output));
        }
        #endregion

        #region Commands
        public void BeginNew(string name = "", string target = "")
        {
            _selectedEntry = null;
            _isNew = true;
            Raise(nameof(SelectedEntry));
            LoadDraft(string.Empty, string.Empty);
            if (name.Length != 0 || target.Length != 0)
            {
                DraftName = name;
                DraftText = target;
            }
        }
        public void Revert()
        {
            if (_isNew)
            {
                _isNew = false;
                LoadDraft(string.Empty, string.Empty);
                Raise(nameof(HasDraft));
                return;
            }
            LoadDraft(_savedTarget, _savedName);
            Status = "Reverted";
        }
        public bool Save()
        {
            if (!CanSave)
                return false;
            string name = _draftName;
            string target = DraftTarget;
            bool wasNew = _isNew;
            EntryKey? selectedKey = _selectedEntry?.Key;
            EntryKey key = Store.Mutate(document =>
            {
                ConfigurationLine line;
                if (wasNew || selectedKey == null)
                    line = document.Add(name, target);
                else
                {
                    line = ConfigurationStore.Find(document, selectedKey);
                    document.Update(line, name, target);
                }
                return ConfigurationStore.KeyOf(document, line);
            });
            _isNew = false;
            Rebuild(key, false);
            Status = wasNew ? $"Added {name}" : $"Saved {name}";
            return true;
        }
        public void Delete()
        {
            if (_selectedEntry == null)
                return;
            EntryViewModel deleted = _selectedEntry;
            int index = Entries.IndexOf(deleted);
            Store.Mutate(document =>
            {
                document.Remove(ConfigurationStore.Find(document, deleted.Key));
                return true;
            });
            _selectedEntry = null;
            _savedName = string.Empty;
            _savedTarget = string.Empty;
            Rebuild(null, false);
            if (Entries.Count != 0)
                Select(Entries[Math.Clamp(index, 0, Entries.Count - 1)]);
            else
                Select(null);
            Status = $"Deleted {deleted.Name}";
        }
        public void Duplicate()
        {
            if (_selectedEntry == null)
                return;
            EntryViewModel original = _selectedEntry;
            EntryKey key = Store.Mutate(document =>
            {
                ConfigurationLine line = ConfigurationStore.Find(document, original.Key);
                ConfigurationLine copy = document.InsertAfter(line, document.UniqueName(original.Name + "-copy"), line.Target);
                return ConfigurationStore.KeyOf(document, copy);
            });
            Rebuild(key, false);
            Status = $"Duplicated {original.Name}";
        }
        public void Move(int direction)
        {
            if (_selectedEntry == null)
                return;
            EntryViewModel moving = _selectedEntry;
            EntryKey key = Store.Mutate(document =>
            {
                ConfigurationLine line = ConfigurationStore.Find(document, moving.Key);
                document.Move(line, direction);
                return ConfigurationStore.KeyOf(document, line);
            });
            Rebuild(key, IsDirty);
            Status = direction < 0 ? $"Moved {moving.Name} up" : $"Moved {moving.Name} down";
        }
        /// <summary>Add a shortcut for each dropped path or address, named after it; how many were added.</summary>
        public int AddTargets(IEnumerable<string> targets)
        {
            List<string> cleaned = [.. targets.Select(target => target.Trim()).Where(target => target.Length != 0 && ConfigurationDocument.ValidateTarget(target) == null)];
            if (cleaned.Count == 0)
                return 0;
            EntryKey last = Store.Mutate(document =>
            {
                EntryKey added = new(string.Empty, 0);
                foreach (string target in cleaned)
                {
                    ConfigurationLine line = document.Add(document.UniqueName(SuggestName(target)), target);
                    added = ConfigurationStore.KeyOf(document, line);
                }
                return added;
            });
            _isNew = false;
            Rebuild(last, false);
            Status = cleaned.Count == 1 ? $"Added {last.Name}" : $"Added {cleaned.Count} shortcuts";
            return cleaned.Count;
        }
        /// <summary>Launch the draft's target, as "lc name args" does, or with the default program, as "lc --open" does.</summary>
        public void Launch(bool withDefaultProgram)
        {
            if (!CanLaunch)
                return;
            string target = DraftTarget;
            string label = _draftName.Length != 0 ? _draftName : target;
            try
            {
                if (target.StartsWith("!?"))
                {
                    ClearOutput();
                    AppendOutput($"> {target[2..]}");
                }
                EntryLauncher.Launch(target, _arguments, withDefaultProgram, line => _post(() => AppendOutput(line)));
                Status = withDefaultProgram ? $"Opened {label}" : $"Launched {label}";
            }
            catch (Exception exception)
            {
                Status = $"Not launched: {exception.Message}";
            }
        }
        /// <summary>The entry Enter in the search box launches: the selected one when it is among the matches, else the first match.</summary>
        public EntryViewModel? LaunchCandidate()
        {
            if (_selectedEntry != null && Entries.Contains(_selectedEntry))
                return _selectedEntry;
            return Entries.FirstOrDefault();
        }
        /// <summary>Read the file again after a change on disk; the draft is kept when it has unsaved changes.</summary>
        public void ReloadFromDisk(bool announce)
        {
            bool changed = Store.Reload();
            Thumbnails.Clear();
            Rebuild(_selectedEntry?.Key, IsDirty);
            if (announce || changed)
                Status = "Reloaded";
        }
        #endregion

        #region Building
        private void Rebuild(EntryKey? select, bool keepDraft)
        {
            ConfigurationDocument document = Store.Document;
            Dictionary<string, EntryViewModel> previous = [];
            foreach (EntryViewModel entry in _all)
                previous.TryAdd(entry.Target, entry);

            List<EntryViewModel> entries = [];
            for (int index = 0; index < document.Lines.Count; index++)
            {
                ConfigurationLine line = document.Lines[index];
                if (line.Kind != ConfigurationLineKind.Entry)
                    continue;
                EntryViewModel entry = new(ConfigurationStore.KeyOf(document, line), line.Target, index + 1);
                // Carry what was already found out about the same target, so a save does not make every picture flicker.
                if (previous.TryGetValue(line.Target, out EntryViewModel? earlier))
                {
                    entry.Info = earlier.Info;
                    entry.Thumbnail = earlier.Thumbnail;
                    entry.ThumbnailSize = earlier.ThumbnailSize;
                }
                entries.Add(entry);
            }
            _problems = document.Problems();
            foreach (ConfigurationProblem problem in _problems)
            {
                EntryViewModel? entry = entries.FirstOrDefault(candidate => candidate.LineNumber == problem.LineNumber);
                if (entry != null)
                    entry.Problem = problem.Message;
            }
            _all = entries;
            Raise(nameof(AllEntries));
            Raise(nameof(Problems));
            Raise(nameof(HasProblems));
            Raise(nameof(ProblemSummary));
            Raise(nameof(ProblemDetails));
            Raise(nameof(IsEmpty));
            Raise(nameof(ShowsSelectHint));
            ApplyFilter();

            EntryViewModel? target = select == null ? null : _all.FirstOrDefault(entry => entry.Key == select);
            if (keepDraft)
            {
                // The draft stays as typed; only the entry it belongs to is looked up again.
                _selectedEntry = target;
                _suppressSelection = true;
                Raise(nameof(SelectedEntry));
                _suppressSelection = false;
                if (target == null && !_isNew)
                    _isNew = true;
                Raise(nameof(IsNew));
                Raise(nameof(DraftHeading));
                DraftChanged(false);
            }
            else if (!_isNew || target != null)
                Select(target);
            RequestAllPictures();
        }
        private void ApplyFilter()
        {
            _suppressSelection = true;
            try
            {
                Regex? pattern = null;
                if (_searchText.Length != 0)
                {
                    try
                    {
                        pattern = new Regex(_searchText, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
                    }
                    catch (ArgumentException)
                    {
                        // Half-typed patterns such as "c:\" are matched as plain text.
                        pattern = new Regex(Regex.Escape(_searchText), RegexOptions.IgnoreCase);
                    }
                }
                Entries.Clear();
                foreach (EntryViewModel entry in _all)
                {
                    if (pattern == null || Matches(pattern, entry.Name) || Matches(pattern, entry.Target))
                        Entries.Add(entry);
                }
            }
            finally
            {
                _suppressSelection = false;
            }
            Raise(nameof(SelectedEntry));
            Raise(nameof(NoMatches));
            Raise(nameof(CountLabel));
        }
        private static bool Matches(Regex pattern, string text)
        {
            try
            {
                return pattern.IsMatch(text);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }
        private void RequestAllPictures()
        {
            int size = PictureSize;
            foreach (EntryViewModel entry in _all)
                RequestPicture(entry, size);
        }
        private void RequestPicture(EntryViewModel entry, int size)
        {
            if (entry.Info != null && entry.ThumbnailSize >= size)
                return;
            string target = entry.Target;
            Task.Run(async () =>
            {
                TargetInfo info = entry.Info ?? TargetInfo.Resolve(target);
                _post(() => entry.Info = info);
                try
                {
                    Avalonia.Media.Imaging.Bitmap? picture = await Thumbnails.GetAsync(info, size);
                    _post(() =>
                    {
                        entry.ThumbnailSize = size;
                        if (picture != null)
                            entry.Thumbnail = picture;
                    });
                }
                catch (Exception)
                {
                    // A picture that cannot be made leaves the glyph in place.
                }
            });
        }
        #endregion

        #region Helpers
        /// <summary>A shortcut name for a dropped path or address that is easy to type after "lc": the file, folder or site name, lower-case, with dashes for spaces.</summary>
        public static string SuggestName(string target)
        {
            string raw;
            if (Uri.TryCreate(target, UriKind.Absolute, out Uri? url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
            {
                string[] parts = url.Host.Split('.');
                IEnumerable<string> meaningful = parts.Where(part => part != "www");
                string[] labels = [.. meaningful];
                raw = labels.Length >= 2 ? labels[^2] : labels.FirstOrDefault() ?? "site";
                string firstSegment = url.AbsolutePath.Trim('/').Split('/').FirstOrDefault() ?? string.Empty;
                if (firstSegment.Length != 0 && firstSegment.Length <= 24)
                    raw += "-" + firstSegment;
            }
            else
            {
                // Split on both separators, so that a Windows path is named the same wherever this runs.
                string trimmed = target.TrimEnd('\\', '/');
                string fileName = trimmed.Split('\\', '/').Last();
                if (fileName.Length == 0 || fileName.EndsWith(':'))
                    raw = trimmed.Replace(":", string.Empty) + "-drive";
                else if (Directory.Exists(target))
                    raw = fileName;
                else
                    raw = Path.GetFileNameWithoutExtension(fileName);
            }
            StringBuilder name = new();
            foreach (char character in raw.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(character) || character is '_' or '.' or '-')
                    name.Append(character);
                else if (char.IsWhiteSpace(character) && name.Length != 0 && name[^1] != '-')
                    name.Append('-');
            }
            string result = name.ToString().Trim('-', '.');
            return result.Length == 0 ? "shortcut" : result;
        }
        private static string Plural(int count, string noun)
            => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
        #endregion
    }
}
