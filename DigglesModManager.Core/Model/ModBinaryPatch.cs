using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DigglesModManager.Model
{
    /// <summary>
    /// Changes bytes in a game file. Either all edits are applied or none.
    /// </summary>
    public class ModBinaryPatch
    {
        /// <summary>
        /// Placeholder for <see cref="File"/>: every existing Diggles.exe/Wiggles.exe.
        /// </summary>
        public const string GameExecutablePlaceholder = "$gameExe";

        /// <summary>
        /// Unique id within the mod.
        /// </summary>
        [JsonPropertyName("id")]
        public string Id { get; set; }

        /// <summary>
        /// "$gameExe" or a path relative to the game directory.
        /// </summary>
        [JsonPropertyName("file")]
        public string File { get; set; }

        /// <summary>
        /// What the patch does.
        /// </summary>
        [JsonPropertyName("description")]
        public ModTranslationString Description { get; set; }

        [JsonPropertyName("edits")]
        public List<ModBinaryEdit> Edits { get; set; } = new List<ModBinaryEdit>();
    }
}
