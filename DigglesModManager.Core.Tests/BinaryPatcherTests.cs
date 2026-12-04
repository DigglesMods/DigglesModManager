using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    public class BinaryPatcherTests
    {
        private static BinaryPatchResult Apply(byte[] data, params ModBinaryPatch[] patches)
        {
            return BinaryPatcher.Apply(data, "Diggles.exe", "ModA", patches);
        }

        [Fact]
        public void Apply_RealMaskPattern_ChangesOnlyTheValueBytes()
        {
            var data = TempGame.FakeExe(4096, 1000);

            var result = Apply(data, TempGame.MaskPatch());

            Assert.True(result.IsSuccess, result.Error);
            var expected = TempGame.With(data, 1003, 0x00, 0x00, 0x01, 0x00);
            Assert.Equal(expected, result.Data);
            var edit = Assert.Single(result.Edits);
            Assert.Equal(1003, edit.Offset);
            Assert.Equal(new byte[] { 0x00, 0x10, 0x00, 0x00 }, edit.Original);
            Assert.Equal(new byte[] { 0x00, 0x00, 0x01, 0x00 }, edit.Patched);
            Assert.Equal("ModA", edit.Mod);
            Assert.Equal("mask-blend-256", edit.Patch);
        }

        [Fact]
        public void Apply_DoesNotChangeTheGivenData()
        {
            var data = TempGame.FakeExe();
            var copy = (byte[])data.Clone();

            Apply(data, TempGame.MaskPatch());

            Assert.Equal(copy, data);
        }

        [Fact]
        public void Apply_PlaceholderInFind_SkipsChangingAddresses()
        {
            var data = new byte[] { 0x90, 0xE8, 0x11, 0x22, 0x33, 0x44, 0x85, 0xC0, 0x90 };

            var result = Apply(data, TempGame.Patch("p", "x", "E8 ?? ?? ?? ?? 85 C0", "?? ?? ?? ?? ?? 31 C0"));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(new byte[] { 0x90, 0xE8, 0x11, 0x22, 0x33, 0x44, 0x31, 0xC0, 0x90 }, result.Data);
            Assert.Equal(6, result.Edits.Single().Offset);
        }

        [Fact]
        public void Apply_PlaceholderInReplace_KeepsTheByteBetweenChangedBytes()
        {
            var data = new byte[] { 1, 2, 3, 4, 5 };

            var result = Apply(data, TempGame.Patch("p", "x", "01 02 03 04 05", "AA ?? BB ?? CC"));

            Assert.Equal(new byte[] { 0xAA, 2, 0xBB, 4, 0xCC }, result.Data);
            var edit = result.Edits.Single();
            Assert.Equal(0, edit.Offset);
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, edit.Original);
            Assert.Equal(new bool[] { true, false, true, false, true }, edit.Written);
        }

        [Fact]
        public void Apply_CountMatches_AllOccurrencesAreChanged()
        {
            var data = new byte[] { 1, 2, 0, 1, 2, 0, 1, 2 };

            var result = Apply(data, TempGame.Patch("p", "x", "01 02", "09 09", 3));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(new byte[] { 9, 9, 0, 9, 9, 0, 9, 9 }, result.Data);
            Assert.Equal(new[] { 0, 3, 6 }, result.Edits.Select(e => e.Offset));
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(2, 1)]
        [InlineData(2, 3)]
        public void Apply_WrongNumberOfOccurrences_IsAnErrorWithModPatchAndSha(int occurrences, int expected)
        {
            var data = new byte[100];
            for (var i = 0; i < occurrences; i++)
            {
                data[10 + i * 10] = 0xAB;
                data[11 + i * 10] = 0xCD;
            }

            var result = Apply(data, TempGame.Patch("my-patch", "x", "AB CD", "00 00", expected));

            Assert.False(result.IsSuccess);
            Assert.Null(result.Data);
            Assert.Contains("ModA", result.Error);
            Assert.Contains("my-patch", result.Error);
            Assert.Contains("Diggles.exe", result.Error);
            Assert.Contains(BinaryPatcher.Sha256(data), result.Error);
            Assert.Contains($"{occurrences} times", result.Error);
        }

        [Fact]
        public void Apply_AlreadyPatchedData_IsAnError()
        {
            var data = TempGame.FakeExe();
            var patched = Apply(data, TempGame.MaskPatch()).Data;

            var second = Apply(patched, TempGame.MaskPatch());

            Assert.False(second.IsSuccess);
            Assert.Contains("already changed", second.Error);
        }

        [Fact]
        public void Apply_IsAtomic_SecondEditFailsSoNothingIsApplied()
        {
            var data = TempGame.FakeExe();
            var patch = TempGame.MaskPatch();
            patch.Edits.Add(new ModBinaryEdit { Find = "DE AD BE EF DE AD BE EF", Replace = "00 00 00 00 00 00 00 00" });

            var result = Apply(data, patch);

            Assert.False(result.IsSuccess);
            Assert.Null(result.Data);
            Assert.Empty(result.Edits);
        }

        [Fact]
        public void Apply_IsAtomic_SecondPatchFailsSoTheFirstOneIsNotReturned()
        {
            var data = TempGame.FakeExe();

            var result = Apply(data, TempGame.MaskPatch("first"), TempGame.Patch("second", "x", "DE AD BE EF DE AD BE EF", "00 00 00 00 00 00 00 00"));

            Assert.False(result.IsSuccess);
            Assert.Null(result.Data);
            Assert.Contains("second", result.Error);
        }

        [Fact]
        public void Apply_LaterEditsSearchInTheResultOfEarlierEdits()
        {
            var data = new byte[] { 1, 2, 3, 4 };
            var patch = TempGame.Patch("p", "x", "01 02", "05 06");
            patch.Edits.Add(new ModBinaryEdit { Find = "05 06 03", Replace = "?? ?? 07" });

            var result = Apply(data, patch);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(new byte[] { 5, 6, 7, 4 }, result.Data);
        }

        [Theory]
        [InlineData("C7 45", "00")]
        [InlineData("C7 45", "00 00 00")]
        [InlineData("C7 4G", "00 00")]
        [InlineData("C7 45", "00 0")]
        [InlineData("", "00")]
        [InlineData("C7 45", "")]
        [InlineData("?? ??", "00 00")]
        [InlineData("C7 45", "?? ??")]
        public void Apply_InvalidEdit_IsAnErrorNamingModPatchAndFile(string find, string replace)
        {
            var result = Apply(TempGame.FakeExe(), TempGame.Patch("bad", "x", find, replace));

            Assert.False(result.IsSuccess);
            Assert.Contains("ModA", result.Error);
            Assert.Contains("bad", result.Error);
            Assert.Contains("Diggles.exe", result.Error);
        }

        [Fact]
        public void Apply_InvalidCount_IsAnError()
        {
            Assert.False(Apply(TempGame.FakeExe(), TempGame.Patch("p", "x", "C7 45", "00 00", 0)).IsSuccess);
            Assert.False(Apply(TempGame.FakeExe(), TempGame.Patch("p", "x", "C7 45", "00 00", -1)).IsSuccess);
        }

        [Fact]
        public void Apply_PatchWithoutIdFileOrEdits_IsAnError()
        {
            var data = TempGame.FakeExe();

            Assert.False(Apply(data, TempGame.Patch(null, "x", "C7", "00")).IsSuccess);
            Assert.False(Apply(data, TempGame.Patch("p", "", "C7", "00")).IsSuccess);
            Assert.False(Apply(data, new ModBinaryPatch { Id = "p", File = "x" }).IsSuccess);
            Assert.False(Apply(data, new ModBinaryPatch { Id = "p", File = "x", Edits = null }).IsSuccess);
            Assert.False(Apply(data, new ModBinaryPatch { Id = "p", File = "x", Edits = new List<ModBinaryEdit> { null } }).IsSuccess);
        }

        [Fact]
        public void Apply_DuplicatePatchIds_IsAnError()
        {
            var result = Apply(TempGame.FakeExe(), TempGame.MaskPatch("same"), TempGame.Patch("same", "x", "00", "01"));

            Assert.False(result.IsSuccess);
            Assert.Contains("same", result.Error);
        }

        [Fact]
        public void Apply_OverlappingChangesOfAnEarlierMod_IsAConflictNamingBothMods()
        {
            var data = TempGame.FakeExe();
            var first = BinaryPatcher.Apply(data, "Diggles.exe", "ModA", new[] { TempGame.MaskPatch("a-patch") });
            Assert.True(first.IsSuccess, first.Error);

            var second = BinaryPatcher.Apply(first.Data, "Diggles.exe", "ModB",
                new[] { TempGame.Patch("b-patch", "x", "45 DC 00 00 01 00", "?? ?? ?? ?? 02 ??") }, first.Edits);

            Assert.False(second.IsSuccess);
            Assert.Contains("ModA", second.Error);
            Assert.Contains("ModB", second.Error);
            Assert.Contains("a-patch", second.Error);
            Assert.Contains("b-patch", second.Error);
            Assert.Contains("0x3ed", second.Error);
        }

        [Fact]
        public void Apply_ChangesThatDoNotOverlap_AreAllowedInTheSameFile()
        {
            var data = TempGame.FakeExe();
            var first = BinaryPatcher.Apply(data, "Diggles.exe", "ModA", new[] { TempGame.MaskPatch("a-patch") });

            var second = BinaryPatcher.Apply(first.Data, "Diggles.exe", "ModB",
                new[] { TempGame.Patch("b-patch", "x", "C7 45 DC 00 00 01 00", "90 90 90 ?? ?? ?? ??") }, first.Edits);

            Assert.True(second.IsSuccess, second.Error);
            Assert.Equal(new byte[] { 0x90, 0x90, 0x90, 0x00, 0x00, 0x01, 0x00 }, second.Data.AsSpan(1000, 7).ToArray());
        }

        [Fact]
        public void Apply_ChangesBetweenWrittenBytesOfAnEarlierMod_AreNotAConflict()
        {
            var data = new byte[] { 1, 2, 3 };
            var first = BinaryPatcher.Apply(data, "f", "ModA", new[] { TempGame.Patch("a", "x", "01 02 03", "AA ?? BB") });

            var second = BinaryPatcher.Apply(first.Data, "f", "ModB", new[] { TempGame.Patch("b", "x", "02", "CC") }, first.Edits);

            Assert.True(second.IsSuccess, second.Error);
            Assert.Equal(new byte[] { 0xAA, 0xCC, 0xBB }, second.Data);
        }

        [Fact]
        public void Apply_TwoPatchesOfTheSameModChangingTheSameByte_IsAConflict()
        {
            var data = new byte[] { 1, 2, 3 };

            var result = Apply(data, TempGame.Patch("p1", "x", "01 02", "05 06"), TempGame.Patch("p2", "x", "06 03", "07 08"));

            Assert.False(result.IsSuccess);
            Assert.Contains("p1", result.Error);
            Assert.Contains("p2", result.Error);
        }

        [Fact]
        public void Apply_OverlappingOccurrencesOfTheSameEdit_IsAConflict()
        {
            var result = Apply(new byte[] { 0, 0, 0 }, TempGame.Patch("p", "x", "00 00", "01 01", 2));

            Assert.False(result.IsSuccess);
        }

        [Fact]
        public void Validate_ValidPatches_ReturnsNull()
        {
            Assert.Null(BinaryPatcher.Validate("ModA", new[] { TempGame.MaskPatch() }));
        }
    }
}
