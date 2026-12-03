using DigglesModManager.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;

namespace DigglesModManager.Service
{
    /// <summary>
    /// A change of bytes made by an edit: from the first to the last byte that the edit writes.
    /// </summary>
    public sealed class AppliedEdit
    {
        public string Mod { get; set; }

        public string Patch { get; set; }

        public int Offset { get; set; }

        public byte[] Original { get; set; }

        public byte[] Patched { get; set; }

        /// <summary>
        /// Which bytes of <see cref="Patched"/> the edit wrote (null: all).
        /// </summary>
        public bool[] Written { get; set; }

        public int End => Offset + Patched.Length;

        public bool IsWritten(int offset)
        {
            var index = offset - Offset;
            return index >= 0 && index < Patched.Length && (Written == null || Written[index]);
        }
    }

    /// <summary>
    /// Result of <see cref="BinaryPatcher.Apply"/>.
    /// </summary>
    public sealed class BinaryPatchResult
    {
        public byte[] Data { get; private set; }

        public List<AppliedEdit> Edits { get; private set; }

        /// <summary>
        /// null if the patch succeeded.
        /// </summary>
        public string Error { get; private set; }

        public bool IsSuccess => Error == null;

        public static BinaryPatchResult Success(byte[] data, List<AppliedEdit> edits)
        {
            return new BinaryPatchResult { Data = data, Edits = edits };
        }

        public static BinaryPatchResult Failure(string error)
        {
            return new BinaryPatchResult { Error = error, Edits = new List<AppliedEdit>() };
        }
    }

    /// <summary>
    /// Applies binary patches to the content of a file. Works on byte arrays only, without any file access.
    /// </summary>
    public static class BinaryPatcher
    {
        private sealed class ParsedEdit
        {
            public HexPattern Find;
            public HexPattern Replace;
            public int Count;
            public int FirstWritten;
            public int LastWritten;
            public string FindText;
        }

        /// <summary>
        /// SHA-256 of the data as lower case hex text.
        /// </summary>
        public static string Sha256(byte[] data)
        {
            return Convert.ToHexStringLower(SHA256.HashData(data));
        }

        /// <summary>
        /// Checks ids, hex texts, lengths and counts.
        /// </summary>
        /// <returns>The first problem, or null if all patches are valid.</returns>
        public static string Validate(string modName, IEnumerable<ModBinaryPatch> patches)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var patch in patches)
            {
                if (patch == null)
                {
                    return $"Mod \"{modName}\": an entry of \"binaryPatches\" is empty";
                }
                if (string.IsNullOrWhiteSpace(patch.Id))
                {
                    return $"Mod \"{modName}\": a binary patch has no \"id\"";
                }
                if (!ids.Add(patch.Id))
                {
                    return $"{Describe(modName, patch)}: the id is used by more than one binary patch of this mod";
                }
                if (string.IsNullOrWhiteSpace(patch.File))
                {
                    return $"{Describe(modName, patch)}: \"file\" is missing";
                }
                var error = TryParseEdits(modName, patch, out _);
                if (error != null)
                {
                    return error;
                }
            }
            return null;
        }

        /// <summary>
        /// Applies the patches to a copy of the data: all of them or none (the given data is never changed).
        /// </summary>
        /// <param name="fileName">Only used in messages.</param>
        /// <param name="previousEdits">Changes of earlier mods. The patches must not write the same bytes.</param>
        public static BinaryPatchResult Apply(byte[] data, string fileName, string modName, IEnumerable<ModBinaryPatch> patches,
            IReadOnlyCollection<AppliedEdit> previousEdits = null)
        {
            patches = patches.ToList();
            var validationError = Validate(modName, patches);
            if (validationError != null)
            {
                return BinaryPatchResult.Failure($"{validationError} (file \"{fileName}\")");
            }

            string sha = null;
            string Where() => $"in \"{fileName}\" (SHA-256 {sha ??= Sha256(data)})";

            var working = (byte[])data.Clone();
            var allEdits = new List<AppliedEdit>(previousEdits ?? Array.Empty<AppliedEdit>());
            var newEdits = new List<AppliedEdit>();

            foreach (var patch in patches)
            {
                TryParseEdits(modName, patch, out var edits);
                foreach (var edit in edits)
                {
                    var matches = edit.Find.FindAll(working);
                    if (matches.Count != edit.Count)
                    {
                        var hint = matches.Count == 0 ? " The file is probably another game version or was already changed." : "";
                        return BinaryPatchResult.Failure($"{Describe(modName, patch)}: \"find\" (\"{edit.FindText}\") was found {matches.Count} {(matches.Count == 1 ? "time" : "times")} {Where()}, but {edit.Count} expected.{hint}");
                    }

                    foreach (var match in matches)
                    {
                        var offset = match + edit.FirstWritten;
                        var length = edit.LastWritten - edit.FirstWritten + 1;
                        var written = new bool[length];
                        for (var i = 0; i < length; i++)
                        {
                            written[i] = edit.Replace.IsFixed(edit.FirstWritten + i);
                        }

                        var conflict = FindConflict(allEdits, offset, written);
                        if (conflict != null)
                        {
                            var conflictOffset = Enumerable.Range(offset, length).First(o => written[o - offset] && conflict.IsWritten(o));
                            return BinaryPatchResult.Failure($"{Describe(modName, patch)}: conflict at offset 0x{conflictOffset.ToString("x", CultureInfo.InvariantCulture)} {Where()}: " +
                                $"the byte was already written by mod \"{conflict.Mod}\" (binary patch \"{conflict.Patch}\")");
                        }

                        var original = working.AsSpan(offset, length).ToArray();
                        for (var i = 0; i < edit.Replace.Length; i++)
                        {
                            if (edit.Replace.IsFixed(i))
                            {
                                working[match + i] = edit.Replace.ByteAt(i);
                            }
                        }
                        var applied = new AppliedEdit
                        {
                            Mod = modName,
                            Patch = patch.Id,
                            Offset = offset,
                            Original = original,
                            Patched = working.AsSpan(offset, length).ToArray(),
                            Written = written,
                        };
                        allEdits.Add(applied);
                        newEdits.Add(applied);
                    }
                }
            }

            return BinaryPatchResult.Success(working, newEdits);
        }

        private static AppliedEdit FindConflict(List<AppliedEdit> edits, int offset, bool[] written)
        {
            var end = offset + written.Length;
            foreach (var other in edits)
            {
                if (other.Offset >= end || other.End <= offset)
                {
                    continue;
                }
                for (var i = 0; i < written.Length; i++)
                {
                    if (written[i] && other.IsWritten(offset + i))
                    {
                        return other;
                    }
                }
            }
            return null;
        }

        /// <returns>The first problem, or null if the edits are valid.</returns>
        private static string TryParseEdits(string modName, ModBinaryPatch patch, out List<ParsedEdit> parsed)
        {
            parsed = new List<ParsedEdit>();
            if (patch.Edits == null || patch.Edits.Count == 0)
            {
                return $"{Describe(modName, patch)}: the patch has no \"edits\"";
            }
            for (var index = 0; index < patch.Edits.Count; index++)
            {
                var edit = patch.Edits[index];
                var position = $"{Describe(modName, patch)}, edit {index + 1}";
                if (edit == null)
                {
                    return $"{position}: the edit is empty";
                }
                if (!HexPattern.TryParse(edit.Find, out var find, out var error))
                {
                    return $"{position}: invalid \"find\": {error}";
                }
                if (!HexPattern.TryParse(edit.Replace, out var replace, out error))
                {
                    return $"{position}: invalid \"replace\": {error}";
                }
                if (find.Length != replace.Length)
                {
                    return $"{position}: \"find\" has {find.Length} bytes, but \"replace\" has {replace.Length} (they have to be equally long)";
                }
                if (!find.HasFixedBytes)
                {
                    return $"{position}: \"find\" consists of \"??\" only";
                }
                if (!replace.HasFixedBytes)
                {
                    return $"{position}: \"replace\" consists of \"??\" only, so it would not change anything";
                }
                if (edit.Count < 1)
                {
                    return $"{position}: \"count\" has to be at least 1";
                }

                var first = 0;
                while (!replace.IsFixed(first))
                {
                    first++;
                }
                var last = replace.Length - 1;
                while (!replace.IsFixed(last))
                {
                    last--;
                }
                parsed.Add(new ParsedEdit { Find = find, Replace = replace, Count = edit.Count, FirstWritten = first, LastWritten = last, FindText = edit.Find.Trim() });
            }
            return null;
        }

        private static string Describe(string modName, ModBinaryPatch patch)
        {
            var description = patch.Description?.getString("en");
            return $"Mod \"{modName}\", binary patch \"{patch.Id}\"" + (string.IsNullOrWhiteSpace(description) ? "" : $" ({description})");
        }
    }
}
