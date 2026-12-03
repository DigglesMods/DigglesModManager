using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    public class RestoreTests
    {
        private sealed class PatchedGame : IDisposable
        {
            public readonly TempGame Game = new TempGame();
            public readonly byte[] Original = TempGame.FakeExe();
            public readonly string Path;
            public readonly byte[] Patched;

            public string CopyPath => Path + "_copy";

            public PatchedGame()
            {
                Path = Game.WriteFile("Diggles.exe", Original);
                var service = new BinaryPatchService();
                var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch() }, Game.Directory);
                Assert.True(service.Write(prepared, Game.Directory));
                Patched = File.ReadAllBytes(Path);
                Game.MakeRestoreDmFindableByModdingService();
            }

            public void Dispose() => Game.Dispose();

            public List<string> Restore() => new ModdingService().Restore();

            public void AssertCleanedUp()
            {
                Assert.False(File.Exists(CopyPath), "_copy is left");
                Assert.False(File.Exists(Game.PathOf(Paths.PatchRestoreFileName)), "restore-patches.json is left");
                Assert.False(File.Exists(TempGame.RestoreDmPathOfModdingService), "restore.dm is left");
                Assert.False(File.Exists(Path + ".tmp"));
            }
        }

        [Fact]
        public void State1_PatchedFileAndOriginalCopy_CopyIsMovedBack()
        {
            using var game = new PatchedGame();
            Assert.NotEqual(game.Original, game.Patched);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State2_PatchedFileAndMissingCopy_OriginalIsRebuiltFromTheChangedBytes()
        {
            using var game = new PatchedGame();
            File.Delete(game.CopyPath);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State2_PatchedFileAndDamagedCopy_OriginalIsRebuiltAndTheDamagedCopyIsNotUsed()
        {
            using var game = new PatchedGame();
            File.WriteAllBytes(game.CopyPath, new byte[] { 1, 2, 3 });

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State2_OriginalCannotBeRebuilt_IsAnErrorAndTheDamagedCopyIsNeverMovedBack()
        {
            using var game = new PatchedGame();
            File.WriteAllBytes(game.CopyPath, new byte[] { 1, 2, 3 });
            var path = game.Game.PathOf(Paths.PatchRestoreFileName);
            File.WriteAllText(path, File.ReadAllText(path).Replace("00 10 00 00", "11 11 11 11"));

            var errors = game.Restore();

            Assert.Single(errors);
            Assert.Contains("Diggles.exe", errors[0]);
            Assert.Equal(game.Patched, File.ReadAllBytes(game.Path));
            Assert.False(File.Exists(game.CopyPath), "the damaged copy is left");
            Assert.True(File.Exists(game.Game.PathOf(Paths.PatchRestoreFileName)));

            File.WriteAllBytes(game.Path, game.Original);
            Assert.Empty(game.Restore());
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            Assert.False(File.Exists(game.Game.PathOf(Paths.PatchRestoreFileName)));
        }

        [Fact]
        public void State1_RestoreFileIsMissing_CopyIsMovedBackAndRestoreDataIsDeleted()
        {
            using var game = new PatchedGame();
            File.Delete(TempGame.RestoreDmPathOfModdingService);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State1_RestoreFileIsMissingAndTheModIsStillActive_FileIsOriginalAgainAndCanBePatchedAgain()
        {
            using var game = new PatchedGame();
            File.Delete(TempGame.RestoreDmPathOfModdingService);

            Assert.Empty(game.Restore());
            var service = new BinaryPatchService();
            var prepared = service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Game.Directory);

            Assert.NotNull(prepared);
            Assert.True(service.Write(prepared, game.Game.Directory));
            Assert.Equal(game.Patched, File.ReadAllBytes(game.Path));
        }

        [Fact]
        public void State1_CopyCannotBeMovedBack_IsAnErrorAndTheRestoreDataIsKept()
        {
            if (!OperatingSystem.IsLinux() || Environment.UserName == "root")
            {
                return;
            }
            using var game = new PatchedGame();
            File.Delete(TempGame.RestoreDmPathOfModdingService);
            File.SetUnixFileMode(game.Game.Directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            List<string> errors;
            try
            {
                errors = game.Restore();
            }
            finally
            {
                File.SetUnixFileMode(game.Game.Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Assert.NotEmpty(errors);
            Assert.Equal(game.Patched, File.ReadAllBytes(game.Path));
            Assert.True(File.Exists(game.CopyPath));
            Assert.True(File.Exists(game.Game.PathOf(Paths.PatchRestoreFileName)));

            Assert.Empty(game.Restore());
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State3_FileIsAlreadyTheOriginal_CopyIsDeletedAndNothingIsChanged()
        {
            using var game = new PatchedGame();
            File.WriteAllBytes(game.Path, game.Original);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State3_FileIsAlreadyTheOriginalAndTheCopyIsMissing_NothingHappens()
        {
            using var game = new PatchedGame();
            File.WriteAllBytes(game.Path, game.Original);
            File.Delete(game.CopyPath);

            Assert.Empty(game.Restore());

            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State4_FileIsNeitherOriginalNorPatched_NewFileIsKeptAndTheOldCopyIsNeverCopiedOverIt()
        {
            using var game = new PatchedGame();
            var update = TempGame.FakeExe(8000, 5000);
            File.WriteAllBytes(game.Path, update);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(update, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void State4_PatchedFileWasChangedAfterwards_FileIsKept()
        {
            using var game = new PatchedGame();
            File.WriteAllBytes(game.Path, TempGame.With(game.Patched, 10, 0xFF));

            Assert.Empty(game.Restore());

            Assert.Equal(0xFF, File.ReadAllBytes(game.Path)[10]);
            game.AssertCleanedUp();
        }

        [Fact]
        public void EachFileHasItsOwnState_TwoExesAreRestoredIndependently()
        {
            using var game = new TempGame();
            var diggles = TempGame.FakeExe(4096, 1000);
            var wiggles = TempGame.FakeExe(5000, 2222);
            game.WriteFile("Diggles.exe", diggles);
            game.WriteFile("Wiggles.exe", wiggles);
            var service = new BinaryPatchService();
            Assert.True(service.Write(service.Prepare("ModA", new[] { TempGame.MaskPatch() }, game.Directory), game.Directory));
            game.MakeRestoreDmFindableByModdingService();
            var updated = TempGame.FakeExe(7000, 100);
            File.WriteAllBytes(game.PathOf("Diggles.exe"), updated);
            File.Delete(game.PathOf("Wiggles.exe_copy"));

            var errors = new ModdingService().Restore();

            Assert.Empty(errors);
            Assert.Equal(updated, File.ReadAllBytes(game.PathOf("Diggles.exe")));
            Assert.Equal(wiggles, File.ReadAllBytes(game.PathOf("Wiggles.exe")));
            Assert.False(File.Exists(game.PathOf("Diggles.exe_copy")));
            Assert.False(File.Exists(game.PathOf("Wiggles.exe_copy")));
        }

        [Fact]
        public void PatchesFileWithoutRestoreFile_IsProcessedAndDeleted()
        {
            using var game = new PatchedGame();
            File.Move(game.CopyPath, game.Path, true);
            File.Delete(TempGame.RestoreDmPathOfModdingService);

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void UnreadablePatchesFile_FallsBackToTheCopies()
        {
            using var game = new PatchedGame();
            File.WriteAllText(game.Game.PathOf(Paths.PatchRestoreFileName), "{ this is not json");

            var errors = game.Restore();

            Assert.Empty(errors);
            Assert.Equal(game.Original, File.ReadAllBytes(game.Path));
            game.AssertCleanedUp();
        }

        [Fact]
        public void PatchesFileWithPathOutsideOfTheGameDirectory_IsIgnored()
        {
            using var game = new PatchedGame();
            var outside = Path.Combine(game.Game.Directory, "..", "dmm-outside-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(outside, new byte[] { 1, 2, 3 });
            try
            {
                var json = File.ReadAllText(game.Game.PathOf(Paths.PatchRestoreFileName)).Replace("\"Diggles.exe\"", "\"" + Path.GetFileName(outside).Insert(0, "../") + "\"");
                File.WriteAllText(game.Game.PathOf(Paths.PatchRestoreFileName), json);

                game.Restore();

                Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(outside));
                Assert.False(File.Exists(outside + "_copy"));
            }
            finally
            {
                File.Delete(outside);
            }
        }

        [Fact]
        public void RestoreWithoutAnyRestoreData_DoesNothing()
        {
            using var game = new TempGame();
            var data = TempGame.FakeExe();
            game.WriteFile("Diggles.exe", data);

            Assert.Empty(new ModdingService().Restore());

            Assert.Equal(data, File.ReadAllBytes(game.PathOf("Diggles.exe")));
        }

        [Fact]
        public void PatchRestoreFile_ContainsTheDocumentedData()
        {
            using var game = new PatchedGame();

            var entry = PatchRestoreFile.Read(game.Game.Directory).Files["Diggles.exe"];

            Assert.Equal(BinaryPatcher.Sha256(game.Original), entry.OriginalSha256);
            Assert.Equal(BinaryPatcher.Sha256(game.Patched), entry.PatchedSha256);
            var edit = Assert.Single(entry.Edits);
            Assert.Equal("ModA", edit.Mod);
            Assert.Equal("mask-blend-256", edit.Patch);
            Assert.Equal("0x3eb", edit.Offset);
            Assert.Equal("00 10 00 00", edit.Original);
            Assert.Equal("00 00 01 00", edit.Patched);
            var json = File.ReadAllText(game.Game.PathOf(Paths.PatchRestoreFileName));
            Assert.Contains("\"originalSha256\"", json);
            Assert.Contains("\"patchedSha256\"", json);
        }
    }
}
