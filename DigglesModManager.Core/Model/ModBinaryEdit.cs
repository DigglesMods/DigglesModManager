using System.Text.Json.Serialization;

namespace DigglesModManager.Model
{
    /// <summary>
    /// One change of a <see cref="ModBinaryPatch"/>.
    /// </summary>
    public class ModBinaryEdit
    {
        /// <summary>
        /// Hex bytes to search for ("??" matches any byte).
        /// </summary>
        [JsonPropertyName("find")]
        public string Find { get; set; }

        /// <summary>
        /// Hex bytes to write, as many as in <see cref="Find"/> ("??" keeps the byte).
        /// </summary>
        [JsonPropertyName("replace")]
        public string Replace { get; set; }

        /// <summary>
        /// Instead of <see cref="Replace"/>: a file of the mod (path relative to the mod directory) whose bytes are written
        /// where <see cref="Find"/> matches. The file may be longer than <see cref="Find"/>.
        /// </summary>
        [JsonPropertyName("replaceFile")]
        public string ReplaceFile { get; set; }

        /// <summary>
        /// Only search in this section of the exe (e.g. ".text").
        /// </summary>
        [JsonPropertyName("section")]
        public string Section { get; set; }

        /// <summary>
        /// Only search near the code that references a string of the exe.
        /// </summary>
        [JsonPropertyName("anchor")]
        public ModBinaryAnchor Anchor { get; set; }

        /// <summary>
        /// How often <see cref="Find"/> has to occur in the searched area (default 1).
        /// </summary>
        [JsonPropertyName("count")]
        public int Count { get; set; } = 1;
    }
}
