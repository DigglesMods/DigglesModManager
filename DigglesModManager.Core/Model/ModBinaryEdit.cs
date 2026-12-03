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
        /// How often <see cref="Find"/> has to occur in the file (default 1).
        /// </summary>
        [JsonPropertyName("count")]
        public int Count { get; set; } = 1;
    }
}
