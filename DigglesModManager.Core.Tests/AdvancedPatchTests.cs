using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    public class AdvancedPatchTests
    {
        private const string Pattern = "C7 45 DC 00 10 00 00";
        private const string Replacement = "?? ?? ?? 00 00 01 00";
        private const string Text = "ground/Msk_%c%c%c%c01.tga";

        private static BinaryPatchResult Apply(byte[] data, ModBinaryEdit edit, Func<string, byte[]> readModFile = null)
        {
            var patch = new ModBinaryPatch { Id = "p", File = "x", Edits = new List<ModBinaryEdit> { edit } };
            return BinaryPatcher.Apply(data, "test.exe", "ModA", new[] { patch }, null, readModFile);
        }

        private static ModBinaryEdit Edit(string section = null, ModBinaryAnchor anchor = null)
        {
            return new ModBinaryEdit { Find = Pattern, Replace = Replacement, Section = section, Anchor = anchor };
        }

        private static ModBinaryAnchor Anchor(int before = 0, int after = 1024, int? reference = null)
        {
            return new ModBinaryAnchor { Text = Text, Before = before, After = after, Reference = reference };
        }

        private static byte[] PeWithPatternAt(params int[] textOffsets)
        {
            var data = TestPe.Build();
            foreach (var offset in textOffsets)
            {
                TestPe.PutInText(data, offset, Pattern);
            }
            return data;
        }

        private static int Value(int textOffset) => TestPe.TextRaw + textOffset + 3;

        [Fact]
        public void Pe_TestFileIsReadable()
        {
            var pe = PeFile.TryParse(TestPe.Build());

            Assert.NotNull(pe);
            Assert.True(pe.TryGetSection(".text", out var start, out var length));
            Assert.Equal((TestPe.TextRaw, TestPe.TextSize), (start, length));
            Assert.True(pe.TryGetSection(".RDATA", out start, out _));
            Assert.Equal(TestPe.RdataRaw, start);
            Assert.False(pe.TryGetSection(".data", out _, out _));
            Assert.Null(PeFile.TryParse(new byte[500]));
            Assert.Null(PeFile.TryParse(new byte[0]));
        }

        [Fact]
        public void Section_LimitsTheSearch()
        {
            var data = PeWithPatternAt(0x100);
            HexPattern.ParseBytes(Pattern).CopyTo(data, TestPe.RdataRaw + 0x20);

            Assert.Contains("2 times", Apply(data, Edit()).Error);

            var result = Apply(data, Edit(".text"));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(Value(0x100), result.Edits.Single().Offset);
            Assert.Equal(0x01, result.Data[Value(0x100) + 2]);
            Assert.Equal(data[TestPe.RdataRaw + 0x23], result.Data[TestPe.RdataRaw + 0x23]);
        }

        [Fact]
        public void Section_PatternOnlyOutsideOfTheSection_IsNotFound()
        {
            var data = PeWithPatternAt();
            HexPattern.ParseBytes(Pattern).CopyTo(data, TestPe.RdataRaw + 0x20);

            var result = Apply(data, Edit(".text"));

            Assert.False(result.IsSuccess);
            Assert.Contains("0 times", result.Error);
            Assert.Contains("section \".text\"", result.Error);
        }

        [Fact]
        public void Section_MissingOrNotAPeFile_IsAnError()
        {
            Assert.Contains("\".data\" does not exist", Apply(PeWithPatternAt(0x100), Edit(".data")).Error);
            Assert.Contains("PE file", Apply(new byte[2000], Edit(".text")).Error);
            Assert.Contains("PE file", Apply(new byte[2000], Edit(null, Anchor())).Error);
        }

        [Fact]
        public void Anchor_LimitsTheSearchToTheCodeAroundTheReference()
        {
            var data = PeWithPatternAt(0x200, 0x900);
            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));

            Assert.Contains("2 times", Apply(data, Edit()).Error);

            var result = Apply(data, Edit(null, Anchor(after: 0x400)));

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(Value(0x200), result.Edits.Single().Offset);
            Assert.Equal(0x10, result.Data[Value(0x900) + 1]);
        }

        [Fact]
        public void Anchor_PatternOutsideOfTheWindow_IsNotFoundAndTheMessageNamesTheAnchor()
        {
            var data = PeWithPatternAt(0x900);
            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));

            var result = Apply(data, Edit(null, Anchor(after: 0x400)));

            Assert.False(result.IsSuccess);
            Assert.Contains("0 times", result.Error);
            Assert.Contains("near the reference to \"" + Text + "\"", result.Error);
        }

        [Fact]
        public void Anchor_Before_SearchesBeforeTheReference()
        {
            var data = PeWithPatternAt(0x100);
            TestPe.PutReference(data, 0x180, TestPe.PutString(data, 0x10, Text));

            Assert.False(Apply(data, Edit(null, Anchor(before: 0, after: 0x100))).IsSuccess);
            Assert.True(Apply(data, Edit(null, Anchor(before: 0x100, after: 0x100))).IsSuccess);
        }

        [Fact]
        public void Anchor_WindowIsLimitedToTheCodeSection()
        {
            var data = PeWithPatternAt(TestPe.TextSize - Pattern.Length / 3 - 1);
            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));
            HexPattern.ParseBytes(Pattern).CopyTo(data, TestPe.RdataRaw + 0x80);

            var result = Apply(data, Edit(null, Anchor(after: 0x10000)));

            Assert.True(result.IsSuccess, result.Error);
            Assert.True(result.Edits.Single().Offset < TestPe.RdataRaw);
        }

        [Fact]
        public void Anchor_StringMissingOrNotUnique_IsAnError()
        {
            var data = PeWithPatternAt(0x200);
            Assert.Contains("0 times", Apply(data, Edit(null, Anchor())).Error);

            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));
            TestPe.PutString(data, 0x100, Text);

            var result = Apply(data, Edit(null, Anchor()));

            Assert.False(result.IsSuccess);
            Assert.Contains("anchor string", result.Error);
            Assert.Contains("2 times", result.Error);
        }

        [Fact]
        public void Anchor_StringIsPartOfALongerString_HasNoReference()
        {
            var data = PeWithPatternAt(0x200);
            var address = TestPe.PutString(data, 0x10, "x" + Text);
            TestPe.PutReference(data, 0x10, address);

            var result = Apply(data, Edit(null, Anchor()));

            Assert.False(result.IsSuccess);
            Assert.Contains("code references the anchor string", result.Error);
            Assert.Contains("0 times", result.Error);
        }

        [Fact]
        public void Anchor_NoReference_IsAnError()
        {
            var data = PeWithPatternAt(0x200);
            TestPe.PutString(data, 0x10, Text);

            var result = Apply(data, Edit(null, Anchor()));

            Assert.False(result.IsSuccess);
            Assert.Contains("0 times", result.Error);
        }

        [Fact]
        public void Anchor_SeveralReferences_NeedTheReferenceNumber()
        {
            var data = PeWithPatternAt(0x200, 0x600);
            var address = TestPe.PutString(data, 0x10, Text);
            TestPe.PutReference(data, 0x10, address);
            TestPe.PutReference(data, 0x500, address);

            var withoutNumber = Apply(data, Edit(null, Anchor(after: 0x300)));
            Assert.False(withoutNumber.IsSuccess);
            Assert.Contains("use \"reference\"", withoutNumber.Error);

            var first = Apply(data, Edit(null, Anchor(after: 0x300, reference: 1)));
            var second = Apply(data, Edit(null, Anchor(after: 0x300, reference: 2)));
            Assert.Equal(Value(0x200), first.Edits.Single().Offset);
            Assert.Equal(Value(0x600), second.Edits.Single().Offset);
            Assert.Contains("no reference 3", Apply(data, Edit(null, Anchor(reference: 3))).Error);
        }

        [Fact]
        public void AnchorAndSection_AreCombined()
        {
            var data = PeWithPatternAt(0x200);
            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));

            var result = Apply(data, Edit(".text", Anchor(after: 0x400)));

            Assert.True(result.IsSuccess, result.Error);

            var notFound = Apply(PeWithPatternAt(), Edit(".text", Anchor()));
            Assert.False(notFound.IsSuccess);
        }

        [Fact]
        public void AnchorAndSection_MessageNamesBothLimits()
        {
            var data = PeWithPatternAt();
            TestPe.PutReference(data, 0x10, TestPe.PutString(data, 0x10, Text));

            Assert.Contains("section \".text\" and near the reference", Apply(data, Edit(".text", Anchor())).Error);
        }

        [Theory]
        [InlineData(-1, 10, null)]
        [InlineData(0, 0, null)]
        [InlineData(0, 10, 0)]
        public void Anchor_InvalidNumbers_AreAnError(int before, int after, int? reference)
        {
            Assert.False(Apply(PeWithPatternAt(0x200), Edit(null, Anchor(before, after, reference))).IsSuccess);
        }

        [Fact]
        public void Anchor_WithoutString_IsAnError()
        {
            Assert.False(Apply(PeWithPatternAt(0x200), Edit(null, new ModBinaryAnchor())).IsSuccess);
        }

        [Fact]
        public void ReplaceFile_WritesTheFileAtTheMatchAndMayBeLongerThanFind()
        {
            var data = PeWithPatternAt(0x100);
            var code = Enumerable.Range(1, 40).Select(i => (byte)i).ToArray();
            var edit = new ModBinaryEdit { Find = Pattern, ReplaceFile = "cave.bin" };

            var result = Apply(data, edit, path => path == "cave.bin" ? code : null);

            Assert.True(result.IsSuccess, result.Error);
            Assert.Equal(code, result.Data.AsSpan(TestPe.TextRaw + 0x100, 40).ToArray());
            var applied = result.Edits.Single();
            Assert.Equal(TestPe.TextRaw + 0x100, applied.Offset);
            Assert.Equal(40, applied.Patched.Length);
            Assert.Equal(data.AsSpan(TestPe.TextRaw + 0x100, 40).ToArray(), applied.Original);
            Assert.All(applied.Written, w => Assert.True(w));
        }

        [Fact]
        public void ReplaceFile_Problems_AreErrors()
        {
            var data = PeWithPatternAt(0x100);
            Func<string, byte[]> read = path => path == "empty.bin" ? new byte[0] : path == "ok.bin" ? new byte[] { 1 } : null;

            Assert.Contains("does not exist in the mod directory", Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "missing.bin" }, read).Error);
            Assert.Contains("is empty", Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "empty.bin" }, read).Error);
            Assert.Contains("cannot be used together", Apply(data, new ModBinaryEdit { Find = Pattern, Replace = "?? ?? ?? 00 00 01 00", ReplaceFile = "ok.bin" }, read).Error);
            Assert.Contains("not a path inside of the mod directory", Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "../ok.bin" }, read).Error);
            Assert.Contains("not a path inside of the mod directory", Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "/ok.bin" }, read).Error);
            Assert.Contains("\"replace\" or \"replaceFile\" is missing", Apply(data, new ModBinaryEdit { Find = Pattern }, read).Error);
            Assert.Contains("does not exist in the mod directory", Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "ok.bin" }).Error);
        }

        [Fact]
        public void ReplaceFile_DoesNotFitAtTheEndOfTheFile_IsAnError()
        {
            var data = PeWithPatternAt();
            var offset = data.Length - Pattern.Split(' ').Length;
            HexPattern.ParseBytes(Pattern).CopyTo(data, offset);

            var result = Apply(data, new ModBinaryEdit { Find = Pattern, ReplaceFile = "big.bin" }, _ => new byte[100]);

            Assert.False(result.IsSuccess);
            Assert.Contains("do not fit", result.Error);
        }

        [Fact]
        public void ReplaceFile_ConflictsWithEarlierChanges()
        {
            var data = PeWithPatternAt(0x100);
            var first = BinaryPatcher.Apply(data, "test.exe", "ModA", new[] { TempGame.Patch("a", "x", Pattern, Replacement) });
            var edit = new ModBinaryEdit { Find = "C7 45 DC 00 00 01 00", ReplaceFile = "cave.bin" };
            var patch = new ModBinaryPatch { Id = "b", File = "x", Edits = new List<ModBinaryEdit> { edit } };

            var result = BinaryPatcher.Apply(first.Data, "test.exe", "ModB", new[] { patch }, first.Edits, _ => new byte[] { 1, 2, 3, 4, 5, 6, 7 });

            Assert.False(result.IsSuccess);
            Assert.Contains("ModA", result.Error);
        }

        [Fact]
        public void Service_ReplaceFile_ReadsFromTheModDirectoryAndIsRestored()
        {
            using var game = new TempGame();
            var original = PeWithPatternAt(0x100);
            var path = game.WriteFile("Diggles.exe", original);
            var modDirectory = Directory.CreateDirectory(game.PathOf("Mods/ModA")).FullName;
            var code = Enumerable.Range(1, 200).Select(i => (byte)i).ToArray();
            File.WriteAllBytes(Path.Combine(modDirectory, "Cave.bin"), code);
            var patch = new ModBinaryPatch { Id = "cave", File = "$gameExe", Edits = new List<ModBinaryEdit> { new ModBinaryEdit { Find = Pattern, ReplaceFile = "cave.bin" } } };
            var service = new BinaryPatchService();

            Assert.True(service.Write(service.Prepare("ModA", new[] { patch }, game.Directory, modDirectory), game.Directory));

            Assert.Equal(code, File.ReadAllBytes(path).AsSpan(TestPe.TextRaw + 0x100, 200).ToArray());
            File.Delete(path + "_copy");
            game.MakeRestoreDmFindableByModdingService();
            Assert.Empty(new ModdingService().Restore());
            Assert.Equal(original, File.ReadAllBytes(path));
        }

        [Fact]
        public void Service_ReplaceFileMissing_IsAnErrorAndNothingIsChanged()
        {
            using var game = new TempGame();
            var original = PeWithPatternAt(0x100);
            game.WriteFile("Diggles.exe", original);
            var modDirectory = Directory.CreateDirectory(game.PathOf("Mods/ModA")).FullName;
            var patch = new ModBinaryPatch { Id = "cave", File = "$gameExe", Edits = new List<ModBinaryEdit> { new ModBinaryEdit { Find = Pattern, ReplaceFile = "none.bin" } } };

            Assert.Null(new BinaryPatchService().Prepare("ModA", new[] { patch }, game.Directory, modDirectory));
            Assert.Null(new BinaryPatchService().Prepare("ModA", new[] { patch }, game.Directory));

            Assert.Equal(original, File.ReadAllBytes(game.PathOf("Diggles.exe")));
        }

        [Fact]
        public void IsReplaceFile_IgnoresCaseAndSeparators()
        {
            var patches = new[] { new ModBinaryPatch { Id = "p", Edits = new List<ModBinaryEdit> { new ModBinaryEdit { ReplaceFile = "Patches\\Cave.bin" } } } };

            Assert.True(BinaryPatchService.IsReplaceFile(patches, "patches/cave.BIN"));
            Assert.True(BinaryPatchService.IsReplaceFile(patches, "./Patches/Cave.bin"));
            Assert.False(BinaryPatchService.IsReplaceFile(patches, "cave.bin"));
            Assert.False(BinaryPatchService.IsReplaceFile(new ModBinaryPatch[0], "cave.bin"));
            Assert.False(BinaryPatchService.IsReplaceFile(new[] { new ModBinaryPatch { Id = "p" } }, "cave.bin"));
        }

        [Fact]
        public void ConfigJson_NewFieldsAreRead()
        {
            using var game = new TempGame();
            var path = game.PathOf("config.json");
            File.WriteAllText(path, @"{ ""name"": { ""en"": ""T"" }, ""binaryPatches"": [ { ""id"": ""p"", ""file"": ""$gameExe"", ""edits"": [
                { ""find"": ""C7"", ""replaceFile"": ""cave.bin"", ""section"": "".text"",
                  ""anchor"": { ""string"": ""ground/x"", ""before"": 8, ""after"": 64, ""reference"": 2 } } ] } ] }");

            var edit = JsonHelper.ReadFile<ModConfig>(path).BinaryPatches.Single().Edits.Single();

            Assert.Equal("cave.bin", edit.ReplaceFile);
            Assert.Equal(".text", edit.Section);
            Assert.Equal(("ground/x", 8, 64, 2), (edit.Anchor.Text, edit.Anchor.Before, edit.Anchor.After, edit.Anchor.Reference));
            Assert.Equal(1024, new ModBinaryAnchor().After);
        }
    }
}
