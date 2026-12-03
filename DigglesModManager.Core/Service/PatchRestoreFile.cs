using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace DigglesModManager.Service
{
    /// <summary>
    /// The file restore-patches.json: the bytes changed by binary patches and the SHA-256 of each file before and after.
    /// Older versions of the mod manager ignore it and restore the files with the backup copies (_copy).
    /// </summary>
    public sealed class PatchRestoreFile
    {
        /// <summary>
        /// One change of bytes. Offset and bytes are hex texts.
        /// </summary>
        public sealed class EditEntry
        {
            [JsonPropertyName("mod")]
            public string Mod { get; set; }

            [JsonPropertyName("patch")]
            public string Patch { get; set; }

            [JsonPropertyName("offset")]
            public string Offset { get; set; }

            [JsonPropertyName("original")]
            public string Original { get; set; }

            [JsonPropertyName("patched")]
            public string Patched { get; set; }

            public static EditEntry From(AppliedEdit edit)
            {
                return new EditEntry
                {
                    Mod = edit.Mod,
                    Patch = edit.Patch,
                    Offset = "0x" + edit.Offset.ToString("x", CultureInfo.InvariantCulture),
                    Original = HexPattern.Format(edit.Original),
                    Patched = HexPattern.Format(edit.Patched),
                };
            }
        }

        /// <summary>
        /// A patched file.
        /// </summary>
        public sealed class FileEntry
        {
            [JsonPropertyName("originalSha256")]
            public string OriginalSha256 { get; set; }

            [JsonPropertyName("patchedSha256")]
            public string PatchedSha256 { get; set; }

            [JsonPropertyName("edits")]
            public List<EditEntry> Edits { get; set; } = new List<EditEntry>();
        }

        /// <summary>
        /// The patched files by their path relative to the game directory (with "/").
        /// </summary>
        [JsonPropertyName("files")]
        public Dictionary<string, FileEntry> Files { get; set; } = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);

        public static string GetPath(string gameDirectory)
        {
            return Path.Combine(gameDirectory, Paths.PatchRestoreFileName);
        }

        public static string ToKey(string gameDirectory, string fileFullPath)
        {
            return RestoreFile.ToStoredPath(gameDirectory, fileFullPath).Replace('\\', '/');
        }

        /// <summary>
        /// Returns null if the file does not exist or cannot be read (then only the backup copies are used).
        /// </summary>
        public static PatchRestoreFile Read(string gameDirectory)
        {
            var path = GetPath(gameDirectory);
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                var restoreFile = JsonHelper.ReadFile<PatchRestoreFile>(path);
                if (restoreFile?.Files == null)
                {
                    return null;
                }
                restoreFile.Files = new Dictionary<string, FileEntry>(restoreFile.Files, StringComparer.OrdinalIgnoreCase);
                return restoreFile;
            }
            catch (Exception ex)
            {
                Log.Warning($"Could not read {path}, binary patches are restored with the backup copies only: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Deletes the file if no file is patched.
        /// </summary>
        public void Write(string gameDirectory)
        {
            var path = GetPath(gameDirectory);
            if (Files.Count == 0)
            {
                File.Delete(path);
                return;
            }
            JsonHelper.WriteFile(path, this);
        }

        /// <summary>
        /// Restores patched files, before the general restore moves the backup copies back. Per file:
        /// current = patched and copy = original: the copy is moved back;
        /// current = patched, copy missing or damaged: the original is rebuilt from the changed bytes;
        /// current = original (e.g. Steam "Verify integrity"): the copy is deleted;
        /// otherwise (e.g. game update): the file is kept and the outdated copy is deleted.
        /// The file is deleted at the end, unless a file could not be restored.
        /// </summary>
        /// <param name="errors">Receives the errors for the user.</param>
        public static void Restore(string gameDirectory, List<string> errors)
        {
            var restoreFile = Read(gameDirectory);
            var allRestored = true;
            if (restoreFile != null)
            {
                var gameDirectoryFullPath = Path.GetFullPath(gameDirectory);
                foreach (var pair in restoreFile.Files)
                {
                    var fullPath = ResolveKey(gameDirectoryFullPath, pair.Key);
                    if (fullPath == null)
                    {
                        Log.Warning($"Ignoring \"{pair.Key}\" in {Paths.PatchRestoreFileName}: the path is not in the game directory");
                        continue;
                    }
                    try
                    {
                        allRestored &= RestoreFileOfEntry(fullPath, pair.Value, errors);
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"Restore of the patched file \"{fullPath}\" failed", ex);
                        errors.Add($"Error occurred: {ex}");
                        allRestored = false;
                    }
                }
            }
            if (allRestored)
            {
                Delete(gameDirectory, errors);
            }
            else
            {
                Log.Warning($"{Paths.PatchRestoreFileName} is kept, because not all patched files could be restored");
            }
        }

        private static void Delete(string gameDirectory, List<string> errors)
        {
            var path = GetPath(gameDirectory);
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Log.Error($"Could not delete \"{path}\"", ex);
                errors.Add($"Error occurred: {ex}");
            }
        }

        private static string ResolveKey(string gameDirectoryFullPath, string key)
        {
            var fullPath = Path.GetFullPath(Path.Combine(gameDirectoryFullPath,
                key.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            var relativePath = Path.GetRelativePath(gameDirectoryFullPath, fullPath);
            if (Path.IsPathRooted(relativePath) || relativePath == ".." || relativePath.StartsWith(".." + Path.DirectorySeparatorChar))
            {
                return null;
            }
            return fullPath;
        }

        /// <returns>false if the file is still patched and the restore data is still needed</returns>
        private static bool RestoreFileOfEntry(string fullPath, FileEntry entry, List<string> errors)
        {
            var copyPath = fullPath + ModdingService.CopyFileSuffix;
            var currentSha = File.Exists(fullPath) ? BinaryPatcher.Sha256(File.ReadAllBytes(fullPath)) : null;
            var copySha = File.Exists(copyPath) ? BinaryPatcher.Sha256(File.ReadAllBytes(copyPath)) : null;
            var originalSha = entry.OriginalSha256?.ToLowerInvariant();
            var patchedSha = entry.PatchedSha256?.ToLowerInvariant();

            if (currentSha == null)
            {
                Log.Warning($"The patched file \"{fullPath}\" does not exist anymore");
                if (copySha != null && copySha == originalSha)
                {
                    File.Move(copyPath, fullPath);
                }
                return true;
            }

            if (currentSha == patchedSha)
            {
                if (copySha == originalSha)
                {
                    // not left to the general restore, which does nothing without restore.dm
                    File.Move(copyPath, fullPath, true);
                    return true;
                }

                // copy missing or damaged: rebuild the original from the changed bytes
                var original = Undo(File.ReadAllBytes(fullPath), entry, originalSha);
                if (original == null)
                {
                    Log.Error($"Cannot restore \"{fullPath}\": the backup copy is {(copySha == null ? "missing" : "damaged")} and the original cannot be rebuilt. Use \"Verify integrity of game files\" in Steam.");
                    errors.Add($"Error occurred: \"{fullPath}\" cannot be restored: the backup copy is {(copySha == null ? "missing" : "damaged")}. Please verify the integrity of the game files in Steam.");
                    DeleteCopy(copyPath, copySha != null);
                    return false;
                }
                Log.Warning($"The backup copy of \"{fullPath}\" is {(copySha == null ? "missing" : "damaged")}: the original was rebuilt from the changed bytes");
                BinaryPatchService.WriteAllBytesAtomic(fullPath, original);
                DeleteCopy(copyPath, copySha != null);
                return true;
            }

            if (currentSha == originalSha)
            {
                // e.g. after Steam "Verify integrity": nothing to restore
                DeleteCopy(copyPath, copySha != null);
                return true;
            }

            // e.g. the game was updated: never copy an old file over a new one
            Log.Warning($"\"{fullPath}\" is neither the original nor the patched file (SHA-256 {currentSha}) and is kept as it is, " +
                $"for example because the game was updated. The outdated backup copy is deleted.");
            DeleteCopy(copyPath, copySha != null);
            return true;
        }

        private static void DeleteCopy(string copyPath, bool exists)
        {
            if (exists)
            {
                File.Delete(copyPath);
            }
        }

        /// <summary>
        /// Writes the original bytes back (last change first).
        /// </summary>
        /// <returns>The original data, or null if the result does not have the expected SHA-256.</returns>
        private static byte[] Undo(byte[] data, FileEntry entry, string originalSha)
        {
            try
            {
                foreach (var edit in Enumerable.Reverse(entry.Edits ?? new List<EditEntry>()))
                {
                    var offset = Convert.ToInt32(edit.Offset.Substring(2), 16);
                    var original = HexPattern.ParseBytes(edit.Original);
                    original.CopyTo(data, offset);
                }
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                return null;
            }
            return BinaryPatcher.Sha256(data) == originalSha ? data : null;
        }
    }
}
