using System.Text.Json.Serialization;

namespace DigglesModManager.Model
{
    /// <summary>
    /// Limits the search of an edit to the code around the reference to a string of the exe.
    /// </summary>
    public class ModBinaryAnchor
    {
        /// <summary>
        /// A string of the exe, e.g. a file name. It has to occur once and has to be referenced by the code.
        /// </summary>
        [JsonPropertyName("string")]
        public string Text { get; set; }

        /// <summary>
        /// Bytes before the reference that are searched (default 0).
        /// </summary>
        [JsonPropertyName("before")]
        public int Before { get; set; }

        /// <summary>
        /// Bytes after the reference that are searched (default 1024).
        /// </summary>
        [JsonPropertyName("after")]
        public int After { get; set; } = 1024;

        /// <summary>
        /// Which reference to use (1 = first in the file), if the code references the string more than once.
        /// </summary>
        [JsonPropertyName("reference")]
        public int? Reference { get; set; }
    }
}
