using System.Text;

namespace LauncherGUI.Services
{
    /// <summary>Splits an arguments line the way a shell hands words to lc: on spaces, with double quotes grouping words and not kept.</summary>
    public static class ArgumentSplitter
    {
        public static string[] Split(string? line)
        {
            List<string> words = [];
            if (string.IsNullOrWhiteSpace(line))
                return [];
            StringBuilder current = new();
            bool inQuotes = false;
            bool hasWord = false;
            foreach (char character in line)
            {
                if (character == '"')
                {
                    inQuotes = !inQuotes;
                    hasWord = true;
                }
                else if (char.IsWhiteSpace(character) && !inQuotes)
                {
                    if (hasWord)
                        words.Add(current.ToString());
                    current.Clear();
                    hasWord = false;
                }
                else
                {
                    current.Append(character);
                    hasWord = true;
                }
            }
            if (hasWord)
                words.Add(current.ToString());
            return [.. words];
        }
        /// <summary>Quote words that contain spaces, for a program's command line.</summary>
        public static string[] QuoteForCommandLine(string[] words)
            => [.. words.Select(word => word.Length == 0 || word.Contains(' ') ? $"\"{word}\"" : word)];
    }
}
