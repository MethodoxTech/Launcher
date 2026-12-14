using Avalonia.Media;
using Avalonia.Media.Imaging;
using LauncherGUI.Services;

namespace LauncherGUI.ViewModels
{
    /// <summary>One shortcut as the list shows it.</summary>
    public sealed class EntryViewModel : ObservableObject
    {
        public EntryViewModel(EntryKey key, string target, int lineNumber)
        {
            Key = key;
            Target = target;
            LineNumber = lineNumber;
            _kind = Glyphs.Guess(target);
        }

        #region Properties
        public EntryKey Key { get; }
        public string Name => Key.Name;
        public string Target { get; }
        public int LineNumber { get; }

        private TargetInfo? _info;
        /// <summary>What the target turned out to be on disk; null until it has been looked at.</summary>
        public TargetInfo? Info
        {
            get => _info;
            set
            {
                if (Set(ref _info, value) && value != null)
                    Kind = value.Kind;
            }
        }
        private TargetKind _kind;
        public TargetKind Kind
        {
            get => _kind;
            private set
            {
                if (!Set(ref _kind, value))
                    return;
                Raise(nameof(Glyph));
                Raise(nameof(GlyphBrush));
                Raise(nameof(KindLabel));
                Raise(nameof(IsMissing));
            }
        }
        public Geometry Glyph => Glyphs.Shape(Kind);
        public IBrush GlyphBrush => Glyphs.Brush(Kind);
        public string KindLabel => Glyphs.Label(Kind);
        public bool IsMissing => Kind == TargetKind.Missing;

        private Bitmap? _thumbnail;
        public Bitmap? Thumbnail
        {
            get => _thumbnail;
            set
            {
                if (Set(ref _thumbnail, value))
                    Raise(nameof(HasThumbnail));
            }
        }
        public bool HasThumbnail => _thumbnail != null;
        /// <summary>A picture file chosen in the GUI to stand for this shortcut, or null for the target's own picture.</summary>
        public string? CustomPicture { get; set; }
        /// <summary>The size the current thumbnail was made for, so a change of view asks for a sharper one only when it needs it.</summary>
        public int ThumbnailSize { get; set; }

        private string? _problem;
        /// <summary>Why lc will not use this entry as written, such as an earlier entry of the same name.</summary>
        public string? Problem
        {
            get => _problem;
            set
            {
                if (Set(ref _problem, value))
                    Raise(nameof(HasProblem));
            }
        }
        public bool HasProblem => _problem != null;
        #endregion
    }
}
