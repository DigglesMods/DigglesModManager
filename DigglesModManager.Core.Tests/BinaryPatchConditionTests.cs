using DigglesModManager.Model;
using DigglesModManager.Service;
using System.IO;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    public class BinaryPatchConditionTests
    {
        private static ModBinaryPatch WithCondition(string id, string variable)
        {
            var patch = TempGame.MaskPatch(id);
            patch.Condition = new ModDirectoryCondition { Type = ModDirectoryConditionType.Variable, Id = variable, Value = true };
            return patch;
        }

        [Fact]
        public void SelectPatches_SkipsPatchesWithFalseCondition()
        {
            using var game = new TempGame();
            var patches = new[] { TempGame.MaskPatch("always"), WithCondition("on", "ON"), WithCondition("off", "OFF") };

            var selected = BinaryPatchService.SelectPatches("ModA", patches, condition => condition.Id == "ON");

            Assert.Equal(new[] { "always", "on" }, selected.Select(p => p.Id));
            Assert.Contains("skipped binary patch \"off\"", File.ReadAllText(game.PathOf(Paths.LogFileName)));
        }

        [Fact]
        public void SelectPatches_PatchWithoutConditionIsNeverChecked()
        {
            var selected = BinaryPatchService.SelectPatches("ModA", new[] { TempGame.MaskPatch() }, _ => false);

            Assert.Single(selected);
        }

        [Fact]
        public void ConfigJson_BinaryPatchesWithCondition_AreRead()
        {
            using var game = new TempGame();
            var path = game.PathOf("config.json");
            File.WriteAllText(path, @"{
                ""name"": { ""en"": ""Test"" },
                ""binaryPatches"": [ {
                    ""id"": ""mask-blend-256"",
                    ""file"": ""$gameExe"",
                    ""description"": { ""en"": ""Mask blend"", ""de"": ""Maske"" },
                    ""condition"": { ""type"": ""variable"", ""id"": ""GROUND_TEXTURES"", ""value"": true },
                    ""edits"": [ { ""find"": ""C7 45 DC 00 10 00 00"", ""replace"": ""?? ?? ?? 00 00 01 00"" } ]
                } ]
            }");

            var patch = Assert.Single(JsonHelper.ReadFile<ModConfig>(path).BinaryPatches);

            Assert.Equal("mask-blend-256", patch.Id);
            Assert.Equal(ModBinaryPatch.GameExecutablePlaceholder, patch.File);
            Assert.Equal("Maske", patch.Description.getString("de"));
            Assert.Equal(ModDirectoryConditionType.Variable, patch.Condition.Type);
            Assert.Equal("GROUND_TEXTURES", patch.Condition.Id);
            Assert.Equal(true, patch.Condition.Value);
            var edit = Assert.Single(patch.Edits);
            Assert.Equal("C7 45 DC 00 10 00 00", edit.Find);
            Assert.Equal(1, edit.Count);
        }

        [Fact]
        public void ConfigJson_WithoutBinaryPatches_HasNone()
        {
            using var game = new TempGame();
            var path = game.PathOf("config.json");
            File.WriteAllText(path, @"{ ""name"": { ""en"": ""Test"" } }");

            Assert.Empty(JsonHelper.ReadFile<ModConfig>(path).BinaryPatches);
        }
    }
}
