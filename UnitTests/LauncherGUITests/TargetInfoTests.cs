using LauncherGUI.Services;

namespace LauncherGUITests
{
    public sealed class TargetInfoTests
    {
        [Fact]
        public void ACommandIsReadAsDivookaRunsIt()
        {
            string folder = Directory.CreateTempSubdirectory("launcher-target").FullName;
            try
            {
                TargetInfo info = TargetInfo.Resolve($"!?echo \"{folder}\"");
                Assert.Equal(TargetKind.Command, info.Kind);
                Assert.True(info.ShowsOutput);
                Assert.Equal("echo", info.Program);
                Assert.Equal(folder, info.ArgumentPath);
                Assert.Equal(folder, info.PicturePath);
                if (!OperatingSystem.IsWindows())
                    Assert.NotNull(info.ProgramPath);
            }
            finally
            {
                Directory.Delete(folder);
            }
        }

        [Fact]
        public void ArgumentsSplitAsAShellWouldPassThem()
        {
            Assert.Equal(["a", "b c", "d"], ArgumentSplitter.Split("a \"b c\" d"));
            Assert.Equal(["a", "\"b c\""], ArgumentSplitter.QuoteForCommandLine(["a", "b c"]));
            Assert.Empty(ArgumentSplitter.Split("   "));
        }

        [Fact]
        public void KindsFollowLcsRules()
        {
            Assert.Equal(TargetKind.Website, TargetInfo.Resolve("https://example.com").Kind);
            Assert.Equal(TargetKind.Missing, TargetInfo.Resolve("/definitely/not/here.exe").Kind);
            Assert.Equal(TargetKind.Folder, TargetInfo.Resolve(Path.GetTempPath()).Kind);
        }
    }
}
