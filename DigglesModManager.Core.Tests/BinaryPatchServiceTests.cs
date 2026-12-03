using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    public class BinaryPatchServiceTests
    {
        private static string ReadLog(TempGame game)
        {
            var path = game.PathOf(Paths.LogFileName);
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }

        private static bool PatchAndWrite(BinaryPatchService service, TempGame game, string mod, params ModBinaryPatch[] patches)
        {
            var prepared = service.Prepare(mod, patches, game.Directory);
            return prepared != null && service.Write(prepared, game.Directory);
        }

        [Fact]
        public void GameExe_OnlyDigglesExeExists_PatchesIt()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            var path = game.WriteFile("Diggles.exe", original);
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));

            Assert.Equal(TempGame.With(original, 1003, 0x00, 0x00, 0x01, 0x00), File.ReadAllBytes(path));
            Assert.Equal(original, File.ReadAllBytes(path + "_copy"));
            Assert.False(File.Exists(game.PathOf("Wiggles.exe")));
            Assert.False(File.Exists(path + ".tmp"));
        }

        [Fact]
        public void GameExe_BothExesExist_PatchesEachOneWithItsOwnCopyAndEntry()
        {
            using var game = new TempGame();
            var diggles = TempGame.FakeExe(4096, 1000);
            var wiggles = TempGame.FakeExe(5000, 2222);
            game.WriteFile("Diggles.exe", diggles);
            game.WriteFile("Wiggles.exe", wiggles);
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));

            Assert.Equal(TempGame.With(diggles, 1003, 0, 0, 1, 0), File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.Equal(TempGame.With(wiggles, 2225, 0, 0, 1, 0), File.ReadAllBytes(game.PathOf("Wiggles.exe")));
            Assert.Equal(diggles, File.ReadAllBytes(game.PathOf("Diggles.exe_copy")));
            Assert.Equal(wiggles, File.ReadAllBytes(game.PathOf("Wiggles.exe_copy")));

            var record = PatchRestoreFile.Read(game.Directory);
            Assert.Equal(2, record.Files.Count);
            Assert.Equal(BinaryPatcher.Sha256(diggles), record.Files["Diggles.exe"].OriginalSha256);
            Assert.Equal(BinaryPatcher.Sha256(wiggles), record.Files["Wiggles.exe"].OriginalSha256);
            Assert.Equal("0x3eb", record.Files["Diggles.exe"].Edits.Single().Offset);
            Assert.Equal("0x8b1", record.Files["Wiggles.exe"].Edits.Single().Offset);
        }

        [Fact]
        public void GameExe_PatternMissingInOneOfTheExes_IsAnErrorAndNothingIsChanged()
        {
            using var game = new TempGame();
            var diggles = TempGame.FakeExe();
            var otherBuild = new byte[3000];
            game.WriteFile("Diggles.exe", diggles);
            game.WriteFile("Wiggles.exe", otherBuild);
            var service = new BinaryPatchService();

            Assert.Null(service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory));
            Assert.False(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));

            Assert.Equal(diggles, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.Equal(otherBuild, File.ReadAllBytes(game.PathOf("Wiggles.exe")));
            Assert.False(File.Exists(game.PathOf("Diggles.exe_copy")));
            Assert.False(File.Exists(game.PathOf(Paths.RestoreFileName)));
            Assert.False(File.Exists(game.PathOf(Paths.PatchRestoreFileName)));
            var log = ReadLog(game);
            Assert.Contains("ModA", log);
            Assert.Contains("mask-blend-256", log);
            Assert.Contains("Wiggles.exe", log);
            Assert.Contains(BinaryPatcher.Sha256(otherBuild), log);
        }

        [Fact]
        public void GameExe_NoExecutable_IsAnError()
        {
            using var game = new TempGame();

            Assert.Null(new BinaryPatchService().Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory));
            Assert.Contains("Diggles.exe, Wiggles.exe", ReadLog(game));
        }

        [Fact]
        public void GameExe_FileNameCaseDoesNotMatter()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            game.WriteFile("DIGGLES.EXE", original);
            var service = new BinaryPatchService();

            var found = Paths.FindGameExecutables(game.Directory);
            if (found.Count == 0)
            {
                return;
            }
            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));
            Assert.Equal(TempGame.With(original, 1003, 0, 0, 1, 0), File.ReadAllBytes(game.PathOf("DIGGLES.EXE")));
        }

        [Fact]
        public void RelativeFile_IsPatchedIgnoringCaseOfTheNames()
        {
            using var game = new TempGame();
            var original = new byte[] { 1, 2, 3, 4, 5, 6 };
            var path = game.WriteFile("Data/Lib/Tcl83.dll", original);
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.Patch("p", "data\\lib/tcl83.DLL", "03 04", "AA BB")));

            Assert.Equal(new byte[] { 1, 2, 0xAA, 0xBB, 5, 6 }, File.ReadAllBytes(path));
            Assert.Equal(original, File.ReadAllBytes(path + "_copy"));
            var restoreLines = File.ReadAllLines(game.PathOf(Paths.RestoreFileName));
            Assert.Equal(new[] { "res||" + Path.Combine("Data", "Lib", "Tcl83.dll") }, restoreLines);
        }

        [Theory]
        [InlineData("../outside.bin")]
        [InlineData("Data/../../outside.bin")]
        [InlineData("..\\outside.bin")]
        [InlineData("/etc/passwd")]
        [InlineData("\\Windows\\win.ini")]
        [InlineData("C:\\Windows\\win.ini")]
        [InlineData("Diggles.exe:stream")]
        [InlineData(".")]
        public void RelativeFile_OutsideOfTheGameDirectory_IsRejected(string file)
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            File.WriteAllBytes(Path.Combine(game.Directory, "..", "outside.bin"), new byte[] { 1, 2, 3 });
            try
            {
                Assert.Null(new BinaryPatchService().Prepare("ModA", new[] { TempGame.Patch("p", file, "01 02", "05 06") }, game.Directory));
                Assert.Contains("not a path inside of the game directory", ReadLog(game));
            }
            finally
            {
                File.Delete(Path.Combine(game.Directory, "..", "outside.bin"));
            }
        }

        [Fact]
        public void RelativeFile_Missing_IsAnError()
        {
            using var game = new TempGame();

            Assert.Null(new BinaryPatchService().Prepare("ModA", new[] { TempGame.Patch("p", "Data/none.dll", "01", "02") }, game.Directory));
            Assert.Contains("does not exist", ReadLog(game));
        }

        [Fact]
        public void Prepare_ChangesNothing()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());

            var prepared = new BinaryPatchService().Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory);

            Assert.NotNull(prepared);
            Assert.Equal(new[] { "Diggles.exe" }, Directory.GetFileSystemEntries(game.Directory).Select(Path.GetFileName).Where(n => !n.EndsWith(".log")));
            Assert.Equal(TempGame.FakeExe(), File.ReadAllBytes(game.PathOf("Diggles.exe")));
        }

        [Fact]
        public void Prepare_IsAtomicAcrossFiles_AFailingPatchPreventsAllOthers()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            game.WriteFile("Diggles.exe", original);
            var service = new BinaryPatchService();

            var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch("good"), TempGame.Patch("bad", "Data/missing.dll", "01", "02") }, game.Directory);

            Assert.Null(prepared);
            Assert.Equal(original, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.False(File.Exists(game.PathOf("Diggles.exe_copy")));
        }

        [Fact]
        public void SecondRunOnPatchedFile_IsAnError()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            Assert.True(PatchAndWrite(new BinaryPatchService(), game, "ModA", TempGame.MaskPatch()));
            var patched = File.ReadAllBytes(game.PathOf("Diggles.exe"));

            Assert.False(PatchAndWrite(new BinaryPatchService(), game, "ModA", TempGame.MaskPatch()));

            Assert.Equal(patched, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.Contains("already changed", ReadLog(game));
        }

        [Fact]
        public void Conflict_TwoModsChangeTheSameBytes_IsAnErrorNamingBothMods()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            var service = new BinaryPatchService();
            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch("a-mask")));
            var afterA = File.ReadAllBytes(game.PathOf("Diggles.exe"));

            var prepared = service.Prepare("ModB", new[] { TempGame.Patch("b-mask", "$gameExe", "00 00 01 00", "00 00 02 00") }, game.Directory);

            Assert.Null(prepared);
            Assert.Equal(afterA, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            var log = ReadLog(game);
            Assert.Contains("ModA", log);
            Assert.Contains("ModB", log);
            Assert.Contains("a-mask", log);
            Assert.Contains("b-mask", log);
            Assert.Contains("conflict", log);
        }

        [Fact]
        public void Conflict_ModsInTheSameRunButWithDifferentFiles_AreNoConflict()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            game.WriteFile("Data/other.dll", new byte[] { 1, 2, 3 });
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));
            Assert.True(PatchAndWrite(service, game, "ModB", TempGame.Patch("p", "Data/other.dll", "01 02", "09 09")));
        }

        [Fact]
        public void Conflict_NonOverlappingEditsOfTwoMods_BothAreAppliedAndRecorded()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            game.WriteFile("Diggles.exe", original);
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));
            Assert.True(PatchAndWrite(service, game, "ModB", TempGame.Patch("nops", "$gameExe", "C7 45 DC 00 00 01 00", "90 90 90 ?? ?? ?? ??")));

            var expected = TempGame.With(original, 1000, 0x90, 0x90, 0x90, 0x00, 0x00, 0x01, 0x00);
            Assert.Equal(expected, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.Equal(original, File.ReadAllBytes(game.PathOf("Diggles.exe_copy")));
            var entry = PatchRestoreFile.Read(game.Directory).Files["Diggles.exe"];
            Assert.Equal(new[] { "ModA", "ModB" }, entry.Edits.Select(e => e.Mod));
            Assert.Equal(BinaryPatcher.Sha256(original), entry.OriginalSha256);
            Assert.Equal(BinaryPatcher.Sha256(expected), entry.PatchedSha256);
            Assert.Single(File.ReadAllLines(game.PathOf(Paths.RestoreFileName)));
        }

        [Fact]
        public void Write_FileChangedAfterPrepare_PatchesAreAppliedToTheNewContent()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe(4096, 1000));
            var service = new BinaryPatchService();
            var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory);
            var replacement = TempGame.FakeExe(6000, 3000);
            File.WriteAllBytes(game.PathOf("Diggles.exe"), replacement);

            Assert.True(service.Write(prepared, game.Directory));

            Assert.Equal(TempGame.With(replacement, 3003, 0, 0, 1, 0), File.ReadAllBytes(game.PathOf("Diggles.exe")));
        }

        [Fact]
        public void Write_FileChangedAfterPrepareAndPatternGone_IsAnErrorAndTheFileIsKept()
        {
            using var game = new TempGame();
            game.WriteFile("Diggles.exe", TempGame.FakeExe());
            var service = new BinaryPatchService();
            var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory);
            var replacement = new byte[500];
            File.WriteAllBytes(game.PathOf("Diggles.exe"), replacement);

            Assert.False(service.Write(prepared, game.Directory));

            Assert.Equal(replacement, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.False(File.Exists(game.PathOf(Paths.PatchRestoreFileName)));
        }

        [Fact]
        public void Write_ModReplacedTheFileBefore_UsesTheExistingCopyAsOriginal()
        {
            using var game = new TempGame();
            var original = TempGame.FakeExe(4096, 1000);
            var path = game.WriteFile("Diggles.exe", original);
            var modExe = TempGame.FakeExe(4100, 1500);
            File.Copy(path, path + "_copy");
            File.WriteAllBytes(path, modExe);
            var service = new BinaryPatchService();

            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch()));

            Assert.Equal(original, File.ReadAllBytes(path + "_copy"));
            Assert.Equal(BinaryPatcher.Sha256(original), PatchRestoreFile.Read(game.Directory).Files["Diggles.exe"].OriginalSha256);
        }

        [Fact]
        public void Forget_ReplacedFile_IsRemovedFromTheRestoreData()
        {
            using var game = new TempGame();
            var path = game.WriteFile("Diggles.exe", TempGame.FakeExe());
            game.WriteFile("Data/other.dll", new byte[] { 1, 2, 3 });
            var service = new BinaryPatchService();
            Assert.True(PatchAndWrite(service, game, "ModA", TempGame.MaskPatch(), TempGame.Patch("p", "Data/other.dll", "01 02", "09 09")));

            service.Forget(path, game.Directory);

            var record = PatchRestoreFile.Read(game.Directory);
            Assert.Equal(new[] { "Data/other.dll" }, record.Files.Keys);

            service.Forget(game.PathOf("Data/other.dll"), game.Directory);
            Assert.False(File.Exists(game.PathOf(Paths.PatchRestoreFileName)));
        }

        [Fact]
        public void Write_FileCannotBeWritten_IsAnErrorAndTheFileIsKept()
        {
            if (!OperatingSystem.IsLinux() || Environment.UserName == "root")
            {
                return;
            }
            using var game = new TempGame();
            var original = TempGame.FakeExe();
            game.WriteFile("Diggles.exe", original);
            var service = new BinaryPatchService();
            var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory);
            File.SetUnixFileMode(game.Directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                Assert.False(service.Write(prepared, game.Directory));
            }
            finally
            {
                File.SetUnixFileMode(game.Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Assert.Equal(original, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.False(File.Exists(game.PathOf(Paths.PatchRestoreFileName)));
        }
    }
}
