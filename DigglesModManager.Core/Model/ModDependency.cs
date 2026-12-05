using System.Text.Json.Serialization;

namespace DigglesModManager.Model
{
    /// <summary>
    /// Another mod this mod depends on. The mod is always applied after the mods it depends on.
    /// </summary>
    /// <example>
    /// "dependencies": [ { "id": "BugFix", "version": "&gt;=1.6" }, { "id": "DigglesHDmod", "required": false } ]
    /// </example>
    public class ModDependency
    {
        /// <summary>
        /// The directory name of the other mod (as in "$if:mod:"). [REQUIRED]
        /// </summary>
        [JsonPropertyName("id"), JsonRequired]
        public string Id { get; set; }

        /// <summary>
        /// true: the other mod is activated together with this mod and has to be installed.
        /// false (optional dependency): if the other mod is active, it is applied before this mod.
        /// Default: true
        /// </summary>
        [JsonPropertyName("required")]
        public bool Required { get; set; } = true;

        /// <summary>
        /// The versions of the other mod this mod works with, as version range (see <see cref="ModVersionRange"/>),
        /// e.g. "&gt;=1.6" or "&gt;=0.3 &lt;1.0". If the installed version does not match, the user is warned, but the mod
        /// can still be activated. Optional (default: any version).
        /// </summary>
        [JsonPropertyName("version")]
        public string Version { get; set; }
    }
}
