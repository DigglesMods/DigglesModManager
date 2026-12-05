using DigglesModManager.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DigglesModManager.Service
{
    /// <summary>
    /// Handles the dependencies between mods (config.json: "dependencies").
    /// Mods are identified by their directory name.
    /// </summary>
    public static class ModDependencyResolver
    {
        private static IEnumerable<ModDependency> DependenciesOf(Mod mod)
        {
            return mod.Config?.Dependencies?.Where(d => !string.IsNullOrWhiteSpace(d?.Id)) ?? Enumerable.Empty<ModDependency>();
        }

        private static bool IsSameMod(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the version of the mod (config.json: "version") or null, if it is missing or not parsable.
        /// </summary>
        public static ModVersion GetVersion(Mod mod)
        {
            return ModVersion.TryParse(mod?.Config?.Version, out var version) ? version : null;
        }

        private static string VersionText(Mod mod)
        {
            return string.IsNullOrWhiteSpace(mod?.Config?.Version) ? "?" : mod.Config.Version.Trim();
        }

        /// <summary>
        /// Checks if the mod manager with the given version can handle the mod (config.json: "modManagerVersion").
        /// Mods without (or with an invalid) range are supported by all versions.
        /// </summary>
        public static bool IsModManagerVersionSupported(Mod mod, ModVersion modManagerVersion)
        {
            if (modManagerVersion == null || !ModVersionRange.TryParse(mod?.Config?.ModManagerVersion, out var range))
            {
                return true;
            }
            return range.IsSatisfiedBy(modManagerVersion);
        }

        /// <summary>
        /// Returns the mods of the given list that cannot be handled by the mod manager with the given version.
        /// </summary>
        public static List<Mod> GetModsNotSupportedByModManager(IEnumerable<Mod> mods, ModVersion modManagerVersion)
        {
            return mods.Where(mod => !IsModManagerVersionSupported(mod, modManagerVersion)).ToList();
        }

        /// <summary>
        /// The error message, if the mod manager with the given version cannot handle the mod. null otherwise.
        /// </summary>
        public static ModTranslationString GetModManagerVersionError(Mod mod, ModVersion modManagerVersion)
        {
            if (IsModManagerVersionSupported(mod, modManagerVersion))
            {
                return null;
            }
            var range = mod.Config.ModManagerVersion.Trim();
            return new ModTranslationString($"This mod requires Mod Manager {range} (this is {modManagerVersion}). Please update the Mod Manager.")
            {
                de = $"Diese Mod benötigt den Mod Manager {range} (dies ist {modManagerVersion}). Bitte aktualisiere den Mod Manager."
            };
        }

        /// <summary>
        /// Warnings about dependencies of the given mod, whose installed version does not match the required version range
        /// (config.json: "dependencies[].version"). Only dependencies contained in the given list are checked.
        /// </summary>
        /// <param name="mod">the mod</param>
        /// <param name="mods">the mods to check (e.g. the active mods)</param>
        public static List<ModTranslationString> GetDependencyVersionWarnings(Mod mod, IEnumerable<Mod> mods)
        {
            var list = mods.ToList();
            var warnings = new List<ModTranslationString>();
            foreach (var dependency in DependenciesOf(mod))
            {
                var dependencyMod = list.FirstOrDefault(m => IsSameMod(m.ModDirectoryName, dependency.Id));
                if (dependencyMod == null || !ModVersionRange.TryParse(dependency.Version, out var range))
                {
                    continue;
                }
                var version = GetVersion(dependencyMod);
                if (version == null)
                {
                    warnings.Add(new ModTranslationString($"Requires the mod \"{dependencyMod}\" {range}, but its version is unknown (installed: {VersionText(dependencyMod)}).")
                    {
                        de = $"Benötigt die Mod \"{dependencyMod}\" {range}, deren Version aber unbekannt ist (installiert: {VersionText(dependencyMod)})."
                    });
                }
                else if (!range.IsSatisfiedBy(version))
                {
                    warnings.Add(new ModTranslationString($"Requires the mod \"{dependencyMod}\" {range} (installed: {VersionText(dependencyMod)}).")
                    {
                        de = $"Benötigt die Mod \"{dependencyMod}\" {range} (installiert: {VersionText(dependencyMod)})."
                    });
                }
            }
            return warnings;
        }

        /// <summary>
        /// Warnings about invalid version ranges in the config.json of the mod. Invalid ranges are ignored.
        /// </summary>
        public static List<ModTranslationString> GetInvalidVersionRangeWarnings(Mod mod)
        {
            var warnings = new List<ModTranslationString>();
            bool IsInvalid(string text) => !string.IsNullOrWhiteSpace(text) && !ModVersionRange.TryParse(text, out _);

            if (IsInvalid(mod.Config?.ModManagerVersion))
            {
                warnings.Add(new ModTranslationString($"The Mod Manager version range \"{mod.Config.ModManagerVersion}\" is invalid and is ignored.")
                {
                    de = $"Der Versionsbereich \"{mod.Config.ModManagerVersion}\" für den Mod Manager ist ungültig und wird ignoriert."
                });
            }
            var entries = DependenciesOf(mod).Select(d => (d.Id, d.Version))
                .Concat(IncompatibilitiesOf(mod).Select(i => (i.Id, i.Version)));
            foreach (var (id, version) in entries.Where(e => IsInvalid(e.Version)))
            {
                warnings.Add(new ModTranslationString($"The version range \"{version}\" for the mod \"{id}\" is invalid and is ignored.")
                {
                    de = $"Der Versionsbereich \"{version}\" für die Mod \"{id}\" ist ungültig und wird ignoriert."
                });
            }
            return warnings;
        }

        /// <summary>
        /// Returns all mods that have to be activated together with the given mod (required dependencies,
        /// recursively), in the order in which they should be applied. The given mod itself is not part of the result.
        /// </summary>
        /// <param name="mod">the mod to be activated</param>
        /// <param name="installedMods">all installed mods</param>
        /// <param name="missing">ids of required mods that are not installed</param>
        public static List<Mod> GetRequiredMods(Mod mod, IEnumerable<Mod> installedMods, out List<string> missing)
        {
            var installed = installedMods.ToList();
            var result = new List<Mod>();
            var missingIds = new List<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { mod.ModDirectoryName };

            void Visit(Mod current)
            {
                foreach (var dependency in DependenciesOf(current).Where(d => d.Required))
                {
                    if (!visited.Add(dependency.Id))
                    {
                        continue;
                    }
                    var dependencyMod = installed.FirstOrDefault(m => IsSameMod(m.ModDirectoryName, dependency.Id));
                    if (dependencyMod == null)
                    {
                        missingIds.Add(dependency.Id);
                        continue;
                    }
                    Visit(dependencyMod);
                    result.Add(dependencyMod);
                }
            }

            Visit(mod);
            missing = missingIds;
            return result;
        }

        /// <summary>
        /// Returns the active mods which require the given mod (directly or indirectly).
        /// </summary>
        public static List<Mod> GetDependentMods(Mod mod, IEnumerable<Mod> activeMods)
        {
            var active = activeMods.ToList();
            var result = new List<Mod>();
            var queue = new Queue<Mod>();
            queue.Enqueue(mod);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var other in active)
                {
                    if (other == mod || result.Contains(other))
                    {
                        continue;
                    }
                    if (DependenciesOf(other).Any(d => d.Required && IsSameMod(d.Id, current.ModDirectoryName)))
                    {
                        result.Add(other);
                        queue.Enqueue(other);
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// Returns the ids of required mods of the given mod that are not active.
        /// </summary>
        public static List<string> GetMissingRequiredMods(Mod mod, IEnumerable<Mod> activeMods)
        {
            var active = activeMods.ToList();
            return DependenciesOf(mod)
                .Where(d => d.Required && !active.Any(m => IsSameMod(m.ModDirectoryName, d.Id)))
                .Select(d => d.Id)
                .ToList();
        }

        /// <summary>
        /// Sorts the active mods so that each mod comes after all active mods it depends on (required and optional).
        /// Otherwise the given order is kept as far as possible (stable topological sort).
        /// </summary>
        /// <param name="activeMods">the active mods in the order chosen by the user</param>
        /// <param name="circularMods">mods with circular dependencies (they keep their order)</param>
        public static List<Mod> SortByDependencies(IList<Mod> activeMods, out List<Mod> circularMods)
        {
            var remaining = activeMods.ToList();
            var result = new List<Mod>();
            circularMods = new List<Mod>();

            bool DependsOnRemaining(Mod mod)
            {
                return DependenciesOf(mod).Any(d => remaining.Any(r => r != mod && IsSameMod(r.ModDirectoryName, d.Id)));
            }

            while (remaining.Count > 0)
            {
                // the first mod (in user order) whose dependencies are all placed already
                var next = remaining.FirstOrDefault(m => !DependsOnRemaining(m));
                if (next == null)
                {
                    // circular dependency: keep the user order of the rest
                    circularMods.AddRange(remaining);
                    result.AddRange(remaining);
                    break;
                }
                result.Add(next);
                remaining.Remove(next);
            }
            return result;
        }

        private static IEnumerable<ModIncompatibility> IncompatibilitiesOf(Mod mod)
        {
            return mod.Config?.Incompatibilities?.Where(i => !string.IsNullOrWhiteSpace(i?.Id)) ?? Enumerable.Empty<ModIncompatibility>();
        }

        /// <summary>
        /// Checks if the incompatibility applies to the given version of the other mod ("version").
        /// Without range it applies to all versions. If the version of the other mod is unknown, it applies, too.
        /// An invalid range is ignored together with the incompatibility, so that a typo does not block the user.
        /// </summary>
        private static bool AppliesTo(ModIncompatibility incompatibility, Mod other)
        {
            if (string.IsNullOrWhiteSpace(incompatibility.Version))
            {
                return true;
            }
            if (!ModVersionRange.TryParse(incompatibility.Version, out var range))
            {
                return false;
            }
            var version = GetVersion(other);
            return version == null || range.IsSatisfiedBy(version);
        }

        /// <summary>
        /// Returns the incompatibility between two mods or null. It is enough if one of both mods declares it.
        /// If both mods declare it, the stricter type wins. An incompatibility with version range only applies,
        /// if the version of the other mod matches.
        /// </summary>
        public static ModIncompatibility GetIncompatibility(Mod a, Mod b)
        {
            if (a == b || IsSameMod(a.ModDirectoryName, b.ModDirectoryName))
            {
                return null;
            }
            return IncompatibilitiesOf(a).Where(i => IsSameMod(i.Id, b.ModDirectoryName) && AppliesTo(i, b))
                .Concat(IncompatibilitiesOf(b).Where(i => IsSameMod(i.Id, a.ModDirectoryName) && AppliesTo(i, a)))
                .OrderBy(i => i.Type) // Error before Warning
                .FirstOrDefault();
        }

        /// <summary>
        /// Checks if two mods are incompatible (with the given type, or with any type if null).
        /// </summary>
        public static bool AreIncompatible(Mod a, Mod b, ModIncompatibilityType? type = null)
        {
            var incompatibility = GetIncompatibility(a, b);
            return incompatibility != null && (type == null || incompatibility.Type == type);
        }

        /// <summary>
        /// Returns the mods of the given list that are incompatible with the given mod (with the given type, or with any type if null).
        /// </summary>
        public static List<Mod> GetIncompatibleMods(Mod mod, IEnumerable<Mod> mods, ModIncompatibilityType? type = null)
        {
            return mods.Where(other => AreIncompatible(mod, other, type)).ToList();
        }

        /// <summary>
        /// Returns all pairs of incompatible mods in the given list (with the given type, or with any type if null).
        /// </summary>
        public static List<(Mod, Mod)> GetIncompatiblePairs(IList<Mod> mods, ModIncompatibilityType? type = null)
        {
            var pairs = new List<(Mod, Mod)>();
            for (var i = 0; i < mods.Count; i++)
            {
                for (var j = i + 1; j < mods.Count; j++)
                {
                    if (AreIncompatible(mods[i], mods[j], type))
                    {
                        pairs.Add((mods[i], mods[j]));
                    }
                }
            }
            return pairs;
        }

        /// <summary>
        /// Messages about the dependencies and incompatibilities of a mod, which are shown in the mod manager.
        /// </summary>
        /// <param name="mod">the mod</param>
        /// <param name="installedMods">all installed mods (to show their names and detect missing mods)</param>
        /// <param name="modManagerVersion">the version of the mod manager (null: not checked)</param>
        public static List<ModMessage> GetDependencyMessages(Mod mod, IEnumerable<Mod> installedMods, ModVersion modManagerVersion = null)
        {
            var installed = installedMods.ToList();
            var messages = new List<ModMessage>();
            var modManagerError = GetModManagerVersionError(mod, modManagerVersion);
            if (modManagerError != null)
            {
                messages.Add(new ModMessage { Type = ModMessageType.Error, Content = modManagerError });
            }
            foreach (var dependency in DependenciesOf(mod))
            {
                var dependencyMod = installed.FirstOrDefault(m => IsSameMod(m.ModDirectoryName, dependency.Id));
                var name = dependencyMod != null ? $"\"{dependencyMod}\"" : $"\"{dependency.Id}\"";
                if (ModVersionRange.TryParse(dependency.Version, out var range))
                {
                    name += $" {range}";
                }
                ModTranslationString text;
                ModMessageType type;
                if (dependencyMod == null && dependency.Required)
                {
                    type = ModMessageType.Error;
                    text = new ModTranslationString($"Requires the mod {name}, which is not installed.")
                    {
                        de = $"Benötigt die Mod {name}, die nicht installiert ist."
                    };
                }
                else if (dependency.Required)
                {
                    type = ModMessageType.Info;
                    text = new ModTranslationString($"Requires the mod {name} (it is activated automatically).")
                    {
                        de = $"Benötigt die Mod {name} (wird automatisch aktiviert)."
                    };
                }
                else
                {
                    if (dependencyMod == null)
                    {
                        continue;
                    }
                    type = ModMessageType.Info;
                    text = new ModTranslationString($"Is applied after the mod {name}, if it is active.")
                    {
                        de = $"Wird nach der Mod {name} angewendet, falls diese aktiv ist."
                    };
                }
                messages.Add(new ModMessage { Type = type, Content = text });
            }
            messages.AddRange(GetDependencyVersionWarnings(mod, installed)
                .Select(text => new ModMessage { Type = ModMessageType.Warning, Content = text }));
            messages.AddRange(GetInvalidVersionRangeWarnings(mod)
                .Select(text => new ModMessage { Type = ModMessageType.Warning, Content = text }));
            // incompatibilities declared by this mod or by the other mod
            foreach (var other in installed)
            {
                var incompatibility = GetIncompatibility(mod, other);
                if (incompatibility == null)
                {
                    continue;
                }
                ModTranslationString text;
                if (incompatibility.Type == ModIncompatibilityType.Error)
                {
                    text = new ModTranslationString($"Cannot be used together with the mod \"{other}\".")
                    {
                        de = $"Kann nicht zusammen mit der Mod \"{other}\" verwendet werden."
                    };
                }
                else
                {
                    text = new ModTranslationString($"Not fully compatible with the mod \"{other}\": if both are active, the changes of the mod higher in the list win.")
                    {
                        de = $"Nicht vollständig kompatibel mit der Mod \"{other}\": Sind beide aktiv, gewinnen die Änderungen der Mod, die weiter oben steht."
                    };
                }
                if (!string.IsNullOrWhiteSpace(incompatibility.Version))
                {
                    // the range refers to the other mod: the one that did not declare it
                    var declaredByThisMod = IncompatibilitiesOf(mod).Contains(incompatibility);
                    var otherMod = declaredByThisMod ? other : mod;
                    text.en += $" (applies to \"{otherMod}\" {incompatibility.Version.Trim()}, installed: {VersionText(otherMod)})";
                    text.de += $" (gilt für \"{otherMod}\" {incompatibility.Version.Trim()}, installiert: {VersionText(otherMod)})";
                }
                if (incompatibility.Reason != null)
                {
                    text.en += $" {incompatibility.Reason.getString("en")}";
                    text.de += $" {incompatibility.Reason.getString("de")}";
                }
                messages.Add(new ModMessage { Type = ModMessageType.Warning, Content = text });
            }
            return messages;
        }
    }
}
