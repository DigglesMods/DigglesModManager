using DigglesModManager.Service;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace DigglesModManager.Tests
{
    public class RestoreFileCompatibilityTests
    {
        private static readonly Regex OldFormat = new Regex(@"^(res|del|dir)\|\|[^|]+$");

        [Fact]
        public void RestoreDm_AfterPatching_HasOnlyLinesOfTheOldFormat()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            game.WriteFile("Data/other.dll", new byte[] { 1, 2, 3 });
            var service = new BinaryPatchService();

            Assert.True(service.Write(service.Prepare("ModA", new[] { TempGame.MaskPatch(), TempGame.Patch("p", "Data/other.dll", "01 02", "09 09") }, game.Directory), game.Directory));

            var lines = File.ReadAllLines(game.PathOf(Paths.RestoreFileName));
            Assert.Equal(2, lines.Length);
            Assert.All(lines, line => Assert.Matches(OldFormat, line));
            Assert.All(lines, line => Assert.StartsWith("res||", line));
            var entries = RestoreFile.Read(game.Directory, game.PathOf(Paths.RestoreFileName));
            Assert.Equal(new[] { game.PathOf("Diggles.exe"), game.PathOf(Path.Combine("Data", "other.dll")) }, entries.Select(e => e.FullPath));
            Assert.All(entries, e => Assert.Equal("res", e.Type));
        }

        [Fact]
        public void RestoreDm_OfOlderVersionsAndNewEntries_AreReadTogether()
        {
            using var game = new TempGame();
            var path = game.PathOf(Paths.RestoreFileName);
            File.WriteAllLines(path, new[]
            {
                "res||Diggles.exe",
                "del||Data\\new.tcl",
                "dir||Data\\NewDir",
                "res||" + game.PathOf("Data/old.tcl"),
            });

            var entries = RestoreFile.Read(game.Directory, path);

            Assert.Equal(new[] { "res", "del", "dir", "res" }, entries.Select(e => e.Type));
            Assert.Equal(game.PathOf("Diggles.exe"), entries[0].FullPath);
        }

        [Fact]
        public void OlderVersion_IgnoresPatchesFileAndRestoresTheExeWithTheCopy()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            var path = game.WriteFile("Diggles.exe", original);
            var service = new BinaryPatchService();
            Assert.True(service.Write(service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory), game.Directory));

            foreach (var entry in RestoreFile.Read(game.Directory, game.PathOf(Paths.RestoreFileName)))
            {
                Assert.Equal("res", entry.Type);
                Assert.True(File.Exists(entry.FullPath + ModdingService.CopyFileSuffix));
                File.Delete(entry.FullPath);
                File.Move(entry.FullPath + ModdingService.CopyFileSuffix, entry.FullPath);
            }

            Assert.Equal(original, File.ReadAllBytes(path));
        }
    }
}
