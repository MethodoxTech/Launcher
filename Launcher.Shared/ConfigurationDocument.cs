using Divooka.Core.Helpers;
using System.Text;

namespace Launcher.Shared
{
    /// <summary>What one line of the configuration file is, read the way lc reads it.</summary>
    public enum ConfigurationLineKind
    {
        /// <summary>An empty or whitespace-only line, which lc skips.</summary>
        Blank,
        /// <summary>A line starting with "#", which lc skips.</summary>
        Comment,
        /// <summary>A "name: target" line.</summary>
        Entry,
        /// <summary>A line lc cannot read as an entry: it has no colon, or nothing before it.</summary>
        Invalid
    }

    /// <summary>One line of the configuration file, kept as it was written until it is edited, so that saving changes nothing a person did not change.</summary>
    public sealed class ConfigurationLine
    {
        internal ConfigurationLine(string text)
        {
            Text = text;
            Option = null;
            Kind = ConfigurationLineKind.Blank;
            Reparse();
        }

        #region Properties
        public ConfigurationLineKind Kind { get; private set; }
        /// <summary>The line exactly as it is stored in the file, without its line break.</summary>
        public string Text { get; private set; }
        /// <summary>The entry this line defines, for an <see cref="ConfigurationLineKind.Entry"/> line; null otherwise.</summary>
        public LaunchOption? Option { get; private set; }
        public string Name => Option?.Name ?? string.Empty;
        public string Target => Option?.Path ?? string.Empty;
        #endregion

        #region Methods
        internal void Replace(string text)
        {
            Text = text;
            Reparse();
        }
        private void Reparse()
        {
            Option = null;
            if (string.IsNullOrWhiteSpace(Text))
                Kind = ConfigurationLineKind.Blank;
            else if (Text.StartsWith('#'))
                Kind = ConfigurationLineKind.Comment;
            else if (LauncherCore.TryParseShortcut(Text, out LaunchOption? option))
            {
                Kind = ConfigurationLineKind.Entry;
                Option = option;
            }
            else
                Kind = ConfigurationLineKind.Invalid;
        }
        #endregion
    }

    /// <summary>Something in the configuration file that stops lc from reading it as intended.</summary>
    public sealed record ConfigurationProblem(int LineNumber, string Message);

    /// <summary>
    /// The configuration file lc, Big White Dot and Launcher GUI share, as a list of lines that can be edited and written back without disturbing comments, blank lines, ordering or untouched entries.
    /// </summary>
    public sealed class ConfigurationDocument
    {
        #region Construction
        private ConfigurationDocument(List<ConfigurationLine> lines, string newLine, bool endsWithNewLine, bool hasByteOrderMark)
        {
            _lines = lines;
            NewLine = newLine;
            EndsWithNewLine = endsWithNewLine;
            HasByteOrderMark = hasByteOrderMark;
        }
        public static ConfigurationDocument Parse(string text, bool hasByteOrderMark = false)
        {
            // Keep whichever line break the file already uses, so that a file edited on Windows stays CRLF and one written by "lc --create" (LF) stays as it is.
            string newLine = text.Contains("\r\n") ? "\r\n" : "\n";
            bool endsWithNewLine = text.EndsWith('\n');
            string body = endsWithNewLine ? text[..^1] : text;
            if (endsWithNewLine && body.EndsWith('\r'))
                body = body[..^1];

            List<ConfigurationLine> lines = [];
            if (text.Length != 0)
            {
                foreach (string line in body.Split('\n'))
                    lines.Add(new ConfigurationLine(line.TrimEnd('\r')));
            }
            return new ConfigurationDocument(lines, newLine, endsWithNewLine, hasByteOrderMark);
        }
        public static ConfigurationDocument Load(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            bool hasByteOrderMark = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            int offset = hasByteOrderMark ? 3 : 0;
            string text = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
            return Parse(text, hasByteOrderMark);
        }
        #endregion

        #region Properties
        private readonly List<ConfigurationLine> _lines;
        public IReadOnlyList<ConfigurationLine> Lines => _lines;
        public IEnumerable<ConfigurationLine> EntryLines => _lines.Where(line => line.Kind == ConfigurationLineKind.Entry);
        public string NewLine { get; }
        public bool EndsWithNewLine { get; }
        public bool HasByteOrderMark { get; }
        #endregion

        #region Reading
        /// <summary>The entries by name, as lc resolves them: the first definition of a name wins.</summary>
        public Dictionary<string, LaunchOption> ToDictionary()
        {
            Dictionary<string, LaunchOption> result = [];
            foreach (ConfigurationLine line in EntryLines)
                result.TryAdd(line.Name, line.Option!);
            return result;
        }
        /// <summary>Lines lc cannot read and names defined more than once.</summary>
        public IReadOnlyList<ConfigurationProblem> Problems()
        {
            List<ConfigurationProblem> problems = [];
            Dictionary<string, int> firstDefinitions = [];
            for (int index = 0; index < _lines.Count; index++)
            {
                ConfigurationLine line = _lines[index];
                int lineNumber = index + 1;
                if (line.Kind == ConfigurationLineKind.Invalid)
                    problems.Add(new ConfigurationProblem(lineNumber, $"Line {lineNumber} is not \"name: target\": {line.Text.Trim()}"));
                else if (line.Kind == ConfigurationLineKind.Entry)
                {
                    if (firstDefinitions.TryGetValue(line.Name, out int firstLine))
                        problems.Add(new ConfigurationProblem(lineNumber, $"\"{line.Name}\" on line {lineNumber} is already defined on line {firstLine}; the first one is used."));
                    else
                        firstDefinitions.Add(line.Name, lineNumber);
                }
            }
            return problems;
        }
        public int LineNumberOf(ConfigurationLine line)
            => _lines.IndexOf(line) + 1;
        /// <summary>The entry line that is the <paramref name="occurrence"/>-th definition (counting from zero) of <paramref name="name"/>; null when there is none.</summary>
        public ConfigurationLine? FindEntry(string name, int occurrence = 0)
        {
            int seen = 0;
            foreach (ConfigurationLine line in EntryLines)
            {
                if (line.Name != name)
                    continue;
                if (seen == occurrence)
                    return line;
                seen++;
            }
            return null;
        }
        /// <summary>Which definition of its name <paramref name="line"/> is, counting from zero; -1 when it is not an entry of this document.</summary>
        public int OccurrenceOf(ConfigurationLine line)
        {
            int seen = 0;
            foreach (ConfigurationLine candidate in EntryLines)
            {
                if (ReferenceEquals(candidate, line))
                    return seen;
                if (candidate.Name == line.Name)
                    seen++;
            }
            return -1;
        }
        public bool Contains(string name)
            => EntryLines.Any(line => line.Name == name);
        /// <summary>A name not yet defined, made from <paramref name="preferred"/>: "notes", then "notes-2", "notes-3" and so on.</summary>
        public string UniqueName(string preferred)
        {
            if (!Contains(preferred))
                return preferred;
            for (int suffix = 2; ; suffix++)
            {
                string candidate = $"{preferred}-{suffix}";
                if (!Contains(candidate))
                    return candidate;
            }
        }
        #endregion

        #region Editing
        /// <summary>Append an entry at the end of the file, where "lc --create" puts one.</summary>
        public ConfigurationLine Add(string name, string target)
        {
            ConfigurationLine line = new(FormatEntry(name, target));
            _lines.Add(line);
            return line;
        }
        /// <summary>Insert an entry right after <paramref name="after"/>.</summary>
        public ConfigurationLine InsertAfter(ConfigurationLine after, string name, string target)
        {
            int index = IndexOfOrThrow(after);
            ConfigurationLine line = new(FormatEntry(name, target));
            _lines.Insert(index + 1, line);
            return line;
        }
        /// <summary>Rewrite an entry. A line whose name and target do not change keeps its exact text.</summary>
        public void Update(ConfigurationLine line, string name, string target)
        {
            IndexOfOrThrow(line);
            if (line.Kind == ConfigurationLineKind.Entry && line.Name == name && line.Target == target)
                return;
            line.Replace(FormatEntry(name, target));
        }
        public void Remove(ConfigurationLine line)
        {
            int index = IndexOfOrThrow(line);
            _lines.RemoveAt(index);
        }
        /// <summary>Swap an entry with the previous (<paramref name="direction"/> below zero) or the next entry, leaving comments and blank lines where they are; whether it moved.</summary>
        public bool Move(ConfigurationLine line, int direction)
        {
            int index = IndexOfOrThrow(line);
            int step = direction < 0 ? -1 : 1;
            for (int other = index + step; other >= 0 && other < _lines.Count; other += step)
            {
                if (_lines[other].Kind != ConfigurationLineKind.Entry)
                    continue;
                (_lines[index], _lines[other]) = (_lines[other], _lines[index]);
                return true;
            }
            return false;
        }
        private int IndexOfOrThrow(ConfigurationLine line)
        {
            int index = _lines.IndexOf(line);
            if (index < 0)
                throw new ArgumentException("The line is not part of this document.", nameof(line));
            return index;
        }
        #endregion

        #region Writing
        public string Serialize()
        {
            StringBuilder builder = new();
            for (int index = 0; index < _lines.Count; index++)
            {
                builder.Append(_lines[index].Text);
                if (index < _lines.Count - 1 || EndsWithNewLine)
                    builder.Append(NewLine);
            }
            return builder.ToString();
        }
        /// <summary>Write the document through a temporary file beside the target, so that lc running at the same moment reads either the old file or the new one, never half of one.</summary>
        public void Save(string path)
        {
            string text = Serialize();
            byte[] body = Encoding.UTF8.GetBytes(text);
            string temporary = path + ".saving";
            using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (HasByteOrderMark)
                    stream.Write([0xEF, 0xBB, 0xBF]);
                stream.Write(body);
            }
            File.Move(temporary, path, true);
        }
        #endregion

        #region Validation
        /// <summary>The line an entry is written as: quoted only where lc would otherwise read the target differently.</summary>
        public static string FormatEntry(string name, string target)
        {
            bool needsQuotes = target.Length >= 2 && target.StartsWith('"') && target.EndsWith('"');
            return needsQuotes ? $"{name}: \"{target}\"" : $"{name}: {target}";
        }
        /// <summary>Why <paramref name="name"/> cannot be a shortcut name lc can launch; null when it can.</summary>
        public static string? ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "A name is required.";
            if (name != name.Trim())
                return "A name cannot start or end with spaces.";
            if (name.Contains(':'))
                return "A name cannot contain \":\".";
            if (name.StartsWith('#'))
                return "A name cannot start with \"#\", which makes the line a comment.";
            if (name.StartsWith('-'))
                return "A name cannot start with \"-\", which lc reads as an option.";
            if (name.Contains('\n') || name.Contains('\r'))
                return "A name must be on one line.";
            return null;
        }
        /// <summary>Why <paramref name="target"/> cannot be stored; null when it can.</summary>
        public static string? ValidateTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return "A target is required.";
            if (target != target.Trim())
                return "A target cannot start or end with spaces.";
            if (target.Contains('\n') || target.Contains('\r'))
                return "A target must be on one line.";
            if (target == "!" || target == "!?")
                return "A command needs a program after \"!\".";
            return null;
        }
        #endregion
    }
}
