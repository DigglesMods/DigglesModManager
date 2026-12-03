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
            public ModBinaryEdit Source;
            public HexPattern Find;
            public string FindText;
            public int Count;

            /// <summary>The bytes to write, starting at <see cref="SpanStart"/> after the start of the match.</summary>
            public byte[] Values;

            /// <summary>Which of the <see cref="Values"/> are written ("??" in replace are not).</summary>
            public bool[] Written;

            public int SpanStart;
        }

        /// <summary>
        /// SHA-256 of the data as lower case hex text.
        /// </summary>
        public static string Sha256(byte[] data)
        {
            return Convert.ToHexStringLower(SHA256.HashData(data));
        }

        /// <summary>
        /// Checks ids, hex texts, lengths and counts (not the files).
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
                var error = TryParseEdits(modName, patch, null, out _);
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
        /// <param name="readModFile">Reads a file of the mod for "replaceFile" (null if it does not exist).</param>
        public static BinaryPatchResult Apply(byte[] data, string fileName, string modName, IEnumerable<ModBinaryPatch> patches,
            IReadOnlyCollection<AppliedEdit> previousEdits = null, Func<string, byte[]> readModFile = null)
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
                var loadError = TryParseEdits(modName, patch, readModFile ?? (_ => null), out var edits);
                if (loadError != null)
                {
                    return BinaryPatchResult.Failure($"{loadError} (file \"{fileName}\")");
                }
                foreach (var edit in edits)
                {
                    var searchError = GetSearchArea(working, edit.Source, out var searchStart, out var searchLength, out var scope);
                    if (searchError != null)
                    {
                        return BinaryPatchResult.Failure($"{Describe(modName, patch)}: {searchError} {Where()}");
                    }

                    var matches = edit.Find.FindAll(working.AsSpan(searchStart, searchLength)).Select(m => m + searchStart).ToList();
                    if (matches.Count != edit.Count)
                    {
                        var hint = matches.Count == 0 ? " The file is probably another game version or was already changed." : "";
                        return BinaryPatchResult.Failure($"{Describe(modName, patch)}: \"find\" (\"{edit.FindText}\") was found {matches.Count} {(matches.Count == 1 ? "time" : "times")} {Where()}" +
                            $"{(scope == null ? "" : ", searching only " + scope)}, but {edit.Count} expected.{hint}");
                    }

                    foreach (var match in matches)
                    {
                        var offset = match + edit.SpanStart;
                        var length = edit.Values.Length;
                        if (offset + length > working.Length)
                        {
                            return BinaryPatchResult.Failure($"{Describe(modName, patch)}: the {length} bytes to write do not fit at offset 0x{offset.ToString("x", CultureInfo.InvariantCulture)} {Where()}");
                        }

                        var conflict = FindConflict(allEdits, offset, edit.Written);
                        if (conflict != null)
                        {
                            var conflictOffset = Enumerable.Range(offset, length).First(o => edit.Written[o - offset] && conflict.IsWritten(o));
                            return BinaryPatchResult.Failure($"{Describe(modName, patch)}: conflict at offset 0x{conflictOffset.ToString("x", CultureInfo.InvariantCulture)} {Where()}: " +
                                $"the byte was already written by mod \"{conflict.Mod}\" (binary patch \"{conflict.Patch}\")");
                        }

                        var original = working.AsSpan(offset, length).ToArray();
                        for (var i = 0; i < length; i++)
                        {
                            if (edit.Written[i])
                            {
                                working[offset + i] = edit.Values[i];
                            }
                        }
                        var applied = new AppliedEdit
                        {
                            Mod = modName,
                            Patch = patch.Id,
                            Offset = offset,
                            Original = original,
                            Patched = working.AsSpan(offset, length).ToArray(),
                            Written = edit.Written,
                        };
                        allEdits.Add(applied);
                        newEdits.Add(applied);
                    }
                }
            }

            return BinaryPatchResult.Success(working, newEdits);
        }

        /// <summary>
        /// The part of the data that an edit searches: all of it, or the section and/or the area around the anchor.
        /// </summary>
        /// <param name="scope">Describes the limit for messages (null if the whole file is searched).</param>
        /// <returns>The problem, or null.</returns>
        private static string GetSearchArea(byte[] data, ModBinaryEdit edit, out int start, out int length, out string scope)
        {
            start = 0;
            length = data.Length;
            scope = null;
            if (string.IsNullOrWhiteSpace(edit.Section) && edit.Anchor == null)
            {
                return null;
            }

            var pe = PeFile.TryParse(data);
            if (pe == null)
            {
                return "\"section\" and \"anchor\" need an exe or dll (PE file), but the file is none (maybe packed or damaged)";
            }

            var scopes = new List<string>();
            if (!string.IsNullOrWhiteSpace(edit.Section))
            {
                if (!pe.TryGetSection(edit.Section.Trim(), out start, out length))
                {
                    return $"the section \"{edit.Section}\" does not exist";
                }
                scopes.Add($"section \"{edit.Section}\"");
            }
            if (edit.Anchor != null)
            {
                if (!pe.TryGetAnchorArea(edit.Anchor, out var anchorStart, out var anchorLength, out var description, out var error))
                {
                    return error;
                }
                var end = edit.Section == null ? anchorStart + anchorLength : Math.Min(start + length, anchorStart + anchorLength);
                start = edit.Section == null ? anchorStart : Math.Max(start, anchorStart);
                length = Math.Max(0, end - start);
                scopes.Add(description);
            }
            scope = string.Join(" and ", scopes);
            return null;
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

        /// <summary>
        /// Parses and checks the edits of a patch. The files for "replaceFile" are only read if readModFile is given.
        /// </summary>
        /// <returns>The first problem, or null if the edits are valid.</returns>
        private static string TryParseEdits(string modName, ModBinaryPatch patch, Func<string, byte[]> readModFile, out List<ParsedEdit> parsed)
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
                if (!find.HasFixedBytes)
                {
                    return $"{position}: \"find\" consists of \"??\" only";
                }
                if (edit.Count < 1)
                {
                    return $"{position}: \"count\" has to be at least 1";
                }
                error = CheckSearchLimits(edit);
                if (error != null)
                {
                    return $"{position}: {error}";
                }

                var parsedEdit = new ParsedEdit { Source = edit, Find = find, FindText = edit.Find.Trim(), Count = edit.Count };
                var hasFile = !string.IsNullOrWhiteSpace(edit.ReplaceFile);
                if (hasFile && !string.IsNullOrWhiteSpace(edit.Replace))
                {
                    return $"{position}: \"replace\" and \"replaceFile\" cannot be used together";
                }
                if (hasFile)
                {
                    if (BinaryPatchService.SplitRelativePath(edit.ReplaceFile) == null)
                    {
                        return $"{position}: \"replaceFile\" (\"{edit.ReplaceFile}\") is not a path inside of the mod directory";
                    }
                    if (readModFile != null)
                    {
                        var bytes = readModFile(edit.ReplaceFile);
                        if (bytes == null)
                        {
                            return $"{position}: \"replaceFile\" (\"{edit.ReplaceFile}\") does not exist in the mod directory";
                        }
                        if (bytes.Length == 0)
                        {
                            return $"{position}: \"replaceFile\" (\"{edit.ReplaceFile}\") is empty";
                        }
                        parsedEdit.Values = bytes;
                        parsedEdit.Written = Enumerable.Repeat(true, bytes.Length).ToArray();
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(edit.Replace))
                    {
                        return $"{position}: \"replace\" or \"replaceFile\" is missing";
                    }
                    if (!HexPattern.TryParse(edit.Replace, out var replace, out error))
                    {
                        return $"{position}: invalid \"replace\": {error}";
                    }
                    if (find.Length != replace.Length)
                    {
                        return $"{position}: \"find\" has {find.Length} bytes, but \"replace\" has {replace.Length} (they have to be equally long)";
                    }
                    if (!replace.HasFixedBytes)
                    {
                        return $"{position}: \"replace\" consists of \"??\" only, so it would not change anything";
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
                    parsedEdit.SpanStart = first;
                    parsedEdit.Values = Enumerable.Range(first, last - first + 1).Select(replace.ByteAt).ToArray();
                    parsedEdit.Written = Enumerable.Range(first, last - first + 1).Select(replace.IsFixed).ToArray();
                }
                parsed.Add(parsedEdit);
            }
            return null;
        }

        private static string CheckSearchLimits(ModBinaryEdit edit)
        {
            if (edit.Section != null && string.IsNullOrWhiteSpace(edit.Section))
            {
                return "\"section\" is empty";
            }
            var anchor = edit.Anchor;
            if (anchor != null)
            {
                if (string.IsNullOrEmpty(anchor.Text))
                {
                    return "\"anchor\" needs a \"string\"";
                }
                if (anchor.Before < 0 || anchor.After < 1)
                {
                    return "\"before\" of the anchor must not be negative and \"after\" has to be at least 1";
                }
                if (anchor.Reference < 1)
                {
                    return "\"reference\" of the anchor has to be at least 1";
                }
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
