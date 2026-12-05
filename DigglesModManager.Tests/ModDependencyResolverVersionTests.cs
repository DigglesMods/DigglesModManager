using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace DigglesModManager.Tests
{
    /// <summary>
    /// Tests of the version requirements (#57). The mods are created in a temporary game directory, because
    /// <see cref="Mod"/> reads its config.json from the mod directory.
    /// </summary>
    public class ModDependencyResolverVersionTests : IDisposable
    {
        private readonly string _gameDirectory;
        private readonly string _oldExePath;

        public ModDependencyResolverVersionTests()
        {
            _oldExePath = Paths.ExePath;
            _gameDirectory = Path.Combine(Path.GetTempPath(), "dmm-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_gameDirectory, Paths.ModDirectoryName));
            Paths.ExePath = _gameDirectory;
        }

        public void Dispose()
        {
            Paths.ExePath = _oldExePath;
            Directory.Delete(_gameDirectory, true);
        }

        private Mod CreateMod(string id, string configBody)
        {
            var directory = Path.Combine(_gameDirectory, Paths.ModDirectoryName, id);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, Paths.ModConfigName),
                $"{{ \"name\": {{ \"en\": \"{id}\" }}{(string.IsNullOrWhiteSpace(configBody) ? "" : ", " + configBody)} }}");
            var mod = new Mod(id);
            Assert.Null(mod.ConfigError);
            return mod;
        }

        private static ModVersion V(string text)
        {
            Assert.True(ModVersion.TryParse(text, out var version));
            return version;
        }

        private static List<string> Texts(IEnumerable<ModMessage> messages, ModMessageType type)
        {
            return messages.Where(m => m.Type == type).Select(m => m.Content.getString("en")).ToList();
        }

        [Fact]
        public void ModManagerVersion()
        {
            var mod = CreateMod("NewFeature", "\"modManagerVersion\": \">=1.5\"");
            var noRange = CreateMod("Old", "");
            var invalid = CreateMod("Typo", "\"modManagerVersion\": \"=>1.5\"");

            Assert.True(ModDependencyResolver.IsModManagerVersionSupported(mod, V("1.5.0")));
            Assert.False(ModDependencyResolver.IsModManagerVersionSupported(mod, V("1.4.0")));
            Assert.True(ModDependencyResolver.IsModManagerVersionSupported(noRange, V("1.4.0")));
            Assert.True(ModDependencyResolver.IsModManagerVersionSupported(invalid, V("1.4.0")));
            Assert.Equal(new[] { mod }, ModDependencyResolver.GetModsNotSupportedByModManager(new[] { mod, noRange, invalid }, V("1.4.0")));

            var errors = Texts(ModDependencyResolver.GetDependencyMessages(mod, new[] { mod }, V("1.4.0")), ModMessageType.Error);
            Assert.Equal(new[] { "This mod requires Mod Manager >=1.5 (this is 1.4.0). Please update the Mod Manager." }, errors);
            Assert.Empty(ModDependencyResolver.GetDependencyMessages(mod, new[] { mod }, V("1.5.0")));

            var warnings = Texts(ModDependencyResolver.GetDependencyMessages(invalid, new[] { invalid }, V("1.4.0")), ModMessageType.Warning);
            Assert.Single(warnings);
            Assert.Contains("=>1.5", warnings[0]);
        }

        [Fact]
        public void DependencyVersion()
        {
            var bugFix = CreateMod("BugFix", "\"version\": \"1.5\"");
            var planner = CreateMod("RevisedPlanner", "\"dependencies\": [ { \"id\": \"BugFix\", \"version\": \">=1.6\" } ]");
            var fine = CreateMod("Fine", "\"dependencies\": [ { \"id\": \"BugFix\", \"version\": \"^1.5\" } ]");
            var noRange = CreateMod("NoRange", "\"dependencies\": [ { \"id\": \"BugFix\" } ]");

            var warnings = ModDependencyResolver.GetDependencyVersionWarnings(planner, new[] { bugFix }).Select(t => t.en).ToList();
            Assert.Equal(new[] { "Requires the mod \"BugFix\" >=1.6 (installed: 1.5)." }, warnings);
            Assert.Empty(ModDependencyResolver.GetDependencyVersionWarnings(fine, new[] { bugFix }));
            Assert.Empty(ModDependencyResolver.GetDependencyVersionWarnings(noRange, new[] { bugFix }));
            // the dependency is not in the list (e.g. not active): nothing to check
            Assert.Empty(ModDependencyResolver.GetDependencyVersionWarnings(planner, new Mod[0]));

            var messages = ModDependencyResolver.GetDependencyMessages(planner, new[] { bugFix, planner });
            Assert.Contains("Requires the mod \"BugFix\" >=1.6 (it is activated automatically).", Texts(messages, ModMessageType.Info));
            Assert.Contains("Requires the mod \"BugFix\" >=1.6 (installed: 1.5).", Texts(messages, ModMessageType.Warning));
            Assert.Empty(Texts(messages, ModMessageType.Error));
        }

        [Fact]
        public void DependencyVersionTooNew()
        {
            var hd = CreateMod("DigglesHDmod", "\"version\": \"v1.0\"");
            var mod = CreateMod("Mod", "\"dependencies\": [ { \"id\": \"DigglesHDmod\", \"required\": false, \"version\": \">=0.3 <1.0\" } ]");
            var warnings = ModDependencyResolver.GetDependencyVersionWarnings(mod, new[] { hd }).Select(t => t.en).ToList();
            Assert.Equal(new[] { "Requires the mod \"DigglesHDmod\" >=0.3 <1.0 (installed: v1.0)." }, warnings);
        }

        [Fact]
        public void DependencyVersionUnknown()
        {
            var noVersion = CreateMod("NoVersion", "");
            var badVersion = CreateMod("BadVersion", "\"version\": \"1.6-beta\"");
            var mod = CreateMod("Mod", "\"dependencies\": [ { \"id\": \"NoVersion\", \"version\": \">=1.0\" }, { \"id\": \"BadVersion\", \"version\": \">=1.0\" } ]");
            var warnings = ModDependencyResolver.GetDependencyVersionWarnings(mod, new[] { noVersion, badVersion }).Select(t => t.en).ToList();
            Assert.Equal(2, warnings.Count);
            Assert.All(warnings, w => Assert.Contains("version is unknown", w));
        }

        [Fact]
        public void InvalidDependencyRangeIsIgnored()
        {
            var bugFix = CreateMod("BugFix", "\"version\": \"1.5\"");
            var mod = CreateMod("Mod", "\"dependencies\": [ { \"id\": \"BugFix\", \"version\": \">=1.6,<2\" } ]");
            Assert.Empty(ModDependencyResolver.GetDependencyVersionWarnings(mod, new[] { bugFix }));
            var warnings = Texts(ModDependencyResolver.GetDependencyMessages(mod, new[] { bugFix, mod }), ModMessageType.Warning);
            Assert.Equal(new[] { "The version range \">=1.6,<2\" for the mod \"BugFix\" is invalid and is ignored." }, warnings);
        }

        [Fact]
        public void IncompatibilityVersion()
        {
            var oldF9 = CreateMod("CommandF9", "\"version\": \"1.1\"");
            var mod = CreateMod("Mod", "\"incompatibilities\": [ { \"id\": \"CommandF9\", \"version\": \"<1.2\" } ]");
            Assert.True(ModDependencyResolver.AreIncompatible(mod, oldF9));
            Assert.True(ModDependencyResolver.AreIncompatible(oldF9, mod));
            var warnings = Texts(ModDependencyResolver.GetDependencyMessages(mod, new[] { mod, oldF9 }), ModMessageType.Warning);
            Assert.Equal(new[] { "Cannot be used together with the mod \"CommandF9\". (applies to \"CommandF9\" <1.2, installed: 1.1)" }, warnings);
            // the message of the other mod names the version of the other mod, too
            warnings = Texts(ModDependencyResolver.GetDependencyMessages(oldF9, new[] { mod, oldF9 }), ModMessageType.Warning);
            Assert.Equal(new[] { "Cannot be used together with the mod \"Mod\". (applies to \"CommandF9\" <1.2, installed: 1.1)" }, warnings);
        }

        [Fact]
        public void IncompatibilityFixedInNewerVersion()
        {
            var newF9 = CreateMod("CommandF9", "\"version\": \"1.2\"");
            var mod = CreateMod("Mod", "\"incompatibilities\": [ { \"id\": \"CommandF9\", \"version\": \"<1.2\" } ]");
            Assert.False(ModDependencyResolver.AreIncompatible(mod, newF9));
            Assert.Empty(ModDependencyResolver.GetIncompatiblePairs(new[] { mod, newF9 }));
            Assert.Empty(ModDependencyResolver.GetDependencyMessages(mod, new[] { mod, newF9 }));
        }

        [Fact]
        public void IncompatibilityWithUnknownVersionApplies()
        {
            var f9 = CreateMod("CommandF9", "");
            var mod = CreateMod("Mod", "\"incompatibilities\": [ { \"id\": \"CommandF9\", \"version\": \"<1.2\" } ]");
            Assert.True(ModDependencyResolver.AreIncompatible(mod, f9, ModIncompatibilityType.Error));
        }

        [Fact]
        public void IncompatibilityWithInvalidRangeIsIgnored()
        {
            var f9 = CreateMod("CommandF9", "\"version\": \"1.1\"");
            var mod = CreateMod("Mod", "\"incompatibilities\": [ { \"id\": \"CommandF9\", \"version\": \"before 1.2\" } ]");
            Assert.False(ModDependencyResolver.AreIncompatible(mod, f9));
            var warnings = Texts(ModDependencyResolver.GetDependencyMessages(mod, new[] { mod, f9 }), ModMessageType.Warning);
            Assert.Equal(new[] { "The version range \"before 1.2\" for the mod \"CommandF9\" is invalid and is ignored." }, warnings);
        }

        [Fact]
        public void IncompatibilityWithoutVersionAppliesToAllVersions()
        {
            var f9 = CreateMod("CommandF9", "\"version\": \"9.9\"");
            var mod = CreateMod("Mod", "\"incompatibilities\": [ { \"id\": \"CommandF9\", \"type\": \"warning\" } ]");
            Assert.True(ModDependencyResolver.AreIncompatible(mod, f9, ModIncompatibilityType.Warning));
        }
    }
}
