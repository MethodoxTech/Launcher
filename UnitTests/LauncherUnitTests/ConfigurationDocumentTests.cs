using Divooka.Core.Helpers;
using Launcher.Shared;
using System.Text;

namespace LauncherUnitTests
{
    /// <summary>The configuration file as the GUI and "lc --create" edit it: what is not edited must come back byte for byte.</summary>
    public class ConfigurationDocumentTests
    {
        private const string Sample = "# Format: <Name>: <Path>\n#   Use ! to start verbatim\n\n# Work\nnotes: C:\\Notes\nsite: https://example.com\n\nworkspace: !code \"C:\\My Folder\"\n";

        [Fact]
        public void AnUntouchedDocumentSerializesExactly()
        {
            Assert.Equal(Sample, ConfigurationDocument.Parse(Sample).Serialize());
            string crlf = Sample.Replace("\n", "\r\n");
            Assert.Equal(crlf, ConfigurationDocument.Parse(crlf).Serialize());
            string noTrailingNewLine = Sample.TrimEnd('\n');
            Assert.Equal(noTrailingNewLine, ConfigurationDocument.Parse(noTrailingNewLine).Serialize());
            Assert.Equal(string.Empty, ConfigurationDocument.Parse(string.Empty).Serialize());
        }

        [Fact]
        public void LinesAreClassifiedAsLcReadsThem()
        {
            ConfigurationDocument document = ConfigurationDocument.Parse(Sample + "broken line\n: nameless\n");
            ConfigurationLineKind[] kinds = [.. document.Lines.Select(line => line.Kind)];
            Assert.Equal(
            [
                ConfigurationLineKind.Comment, ConfigurationLineKind.Comment, ConfigurationLineKind.Blank, ConfigurationLineKind.Comment,
                ConfigurationLineKind.Entry, ConfigurationLineKind.Entry, ConfigurationLineKind.Blank, ConfigurationLineKind.Entry,
                ConfigurationLineKind.Invalid, ConfigurationLineKind.Invalid
            ], kinds);
            Assert.Equal(["notes", "site", "workspace"], document.EntryLines.Select(line => line.Name));
        }

        [Fact]
        public void EditingOneEntryLeavesEveryOtherLineAlone()
        {
            ConfigurationDocument document = ConfigurationDocument.Parse(Sample);
            ConfigurationLine site = document.FindEntry("site")!;
            document.Update(site, "web", "https://example.org");
            Assert.Equal(Sample.Replace("site: https://example.com", "web: https://example.org"), document.Serialize());
        }

        [Fact]
        public void AnUpdateThatChangesNothingKeepsTheOriginalSpelling()
        {
            const string text = "notes   :   \"C:\\Notes\"\n";
            ConfigurationDocument document = ConfigurationDocument.Parse(text);
            ConfigurationLine notes = document.FindEntry("notes")!;
            document.Update(notes, "notes", "C:\\Notes");
            Assert.Equal(text, document.Serialize());
        }

        [Fact]
        public void AddAppendsRemoveDeletesAndMoveSkipsComments()
        {
            ConfigurationDocument document = ConfigurationDocument.Parse(Sample);
            document.Add("music", "D:\\Music");
            Assert.EndsWith("workspace: !code \"C:\\My Folder\"\nmusic: D:\\Music\n", document.Serialize());

            document.Remove(document.FindEntry("site")!);
            Assert.DoesNotContain("site:", document.Serialize());

            // Moving workspace up swaps it with notes across the blank line; the blank and the comments stay put.
            ConfigurationLine workspace = document.FindEntry("workspace")!;
            Assert.True(document.Move(workspace, -1));
            Assert.Equal(["workspace", "notes", "music"], document.EntryLines.Select(line => line.Name));
            Assert.StartsWith("# Format: <Name>: <Path>\n#   Use ! to start verbatim\n\n# Work\nworkspace:", document.Serialize());
            Assert.False(document.Move(workspace, -1));
        }

        [Fact]
        public void InsertAfterAndUniqueNames()
        {
            ConfigurationDocument document = ConfigurationDocument.Parse(Sample);
            ConfigurationLine notes = document.FindEntry("notes")!;
            string name = document.UniqueName("notes");
            Assert.Equal("notes-2", name);
            document.InsertAfter(notes, name, notes.Target);
            Assert.Equal(["notes", "notes-2", "site", "workspace"], document.EntryLines.Select(line => line.Name));
            Assert.Equal("notes-3", document.UniqueName("notes"));
        }

        [Fact]
        public void DuplicatesAndBrokenLinesAreProblemsAndTheFirstDefinitionWins()
        {
            ConfigurationDocument document = ConfigurationDocument.Parse("a: C:\\First\nnot an entry\na: C:\\Second\n");
            IReadOnlyList<ConfigurationProblem> problems = document.Problems();
            Assert.Equal([2, 3], problems.Select(problem => problem.LineNumber));
            Assert.Equal("C:\\First", document.ToDictionary()["a"].Path);
            Assert.Equal(1, document.OccurrenceOf(document.FindEntry("a", 1)!));
        }

        [Fact]
        public void TargetsThatLcWouldReadDifferentlyAreQuoted()
        {
            // A target that is itself wrapped in quotes would lose them when read back, so it is written inside another pair.
            string line = ConfigurationDocument.FormatEntry("quoted", "\"C:\\a b\"");
            Assert.Equal("quoted: \"\"C:\\a b\"\"", line);
            Assert.Equal("\"C:\\a b\"", LauncherCore.ParseShortcut(line).Path);
            Assert.Equal("plain: C:\\a b", ConfigurationDocument.FormatEntry("plain", "C:\\a b"));
        }

        [Fact]
        public void ACommandKeepsTheClosingQuoteOfItsLastArgument()
        {
            LaunchOption option = LauncherCore.ParseShortcut("workspace: !code \"C:\\My Folder\"");
            Assert.Equal("!code \"C:\\My Folder\"", option.Path);
            Assert.Equal("C:\\My Folder", LauncherCore.ParseShortcut("folder: \"C:\\My Folder\"").Path);
        }

        [Theory]
        [InlineData("", false)]
        [InlineData("notes", true)]
        [InlineData("my notes", true)]
        [InlineData(" notes", false)]
        [InlineData("a:b", false)]
        [InlineData("#tag", false)]
        [InlineData("-x", false)]
        public void NameValidation(string name, bool valid)
            => Assert.Equal(valid, ConfigurationDocument.ValidateName(name) == null);

        [Theory]
        [InlineData("", false)]
        [InlineData("C:\\Notes", true)]
        [InlineData("!", false)]
        [InlineData("!?", false)]
        [InlineData("!?git status", true)]
        [InlineData("C:\\Notes ", false)]
        public void TargetValidation(string target, bool valid)
            => Assert.Equal(valid, ConfigurationDocument.ValidateTarget(target) == null);

        [Fact]
        public void SaveKeepsAByteOrderMarkAndLineBreaks()
        {
            string folder = Directory.CreateTempSubdirectory("launcher-tests").FullName;
            try
            {
                string path = Path.Combine(folder, "Configurations.yaml");
                byte[] original = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("# Notes\r\na: C:\\A\r\n")];
                File.WriteAllBytes(path, original);
                ConfigurationDocument document = ConfigurationDocument.Load(path);
                document.Add("b", "C:\\B");
                document.Save(path);
                byte[] saved = File.ReadAllBytes(path);
                Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("# Notes\r\na: C:\\A\r\nb: C:\\B\r\n")], saved);
                Assert.False(File.Exists(path + ".saving"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
