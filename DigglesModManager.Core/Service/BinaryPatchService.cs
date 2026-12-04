using DigglesModManager.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DigglesModManager.Service
{
    /// <summary>
    /// Applies the binary patches of the mods during "Let's Mod": <see cref="Prepare"/> checks them in memory,
    /// <see cref="Write"/> writes them. Remembers the changes of one run to detect conflicts and to restore them.
    /// </summary>
    public sealed class BinaryPatchService
    {
        /// <summary>
        /// A game file with the checked patches of one mod.
        /// </summary>
        public sealed class PreparedFile
        {
            public string FullPath { get; set; }
            public string DisplayName { get; set; }
            public List<ModBinaryPatch> Patches { get; } = new List<ModBinaryPatch>();

            public string ShaBefore { get; set; }

            public byte[] Data { get; set; }

            public List<AppliedEdit> Edits { get; } = new List<AppliedEdit>();
        }

        /// <summary>
        /// The checked patches of one mod.
        /// </summary>
        public sealed class PreparedPatches
        {
            public string ModName { get; set; }
            public string ModDirectory { get; set; }
            public List<PreparedFile> Files { get; } = new List<PreparedFile>();
        }

        private sealed class FileState
        {
            public string OriginalSha256;
            public string PatchedSha256;
            public readonly List<AppliedEdit> Edits = new List<AppliedEdit>();
        }

        /// <summary>
        /// The files patched during the current "Let's Mod" (full path → state).
        /// </summary>
        private readonly Dictionary<string, FileState> _files = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Forgets all changes (call when the game files are restored).
        /// </summary>
        public void Reset()
        {
            _files.Clear();
        }

        /// <summary>
        /// The patches whose condition is true (or that have none).
        /// </summary>
        public static List<ModBinaryPatch> SelectPatches(string modName, IEnumerable<ModBinaryPatch> patches, Func<ModDirectoryCondition, bool> isTrue)
        {
            var selected = new List<ModBinaryPatch>();
            foreach (var patch in patches)
            {
                if (patch?.Condition == null || isTrue(patch.Condition))
                {
                    selected.Add(patch);
                }
                else
                {
                    Log.Info($"Mod \"{modName}\": skipped binary patch \"{patch.Id}\" because its condition is not met");
                }
            }
            return selected;
        }

        /// <summary>
        /// Checks all patches of a mod in memory and logs errors. Changes nothing.
        /// </summary>
        /// <returns>null if a patch cannot be applied</returns>
        /// <param name="modDirectory">Directory of the mod, where the files for "replaceFile" are.</param>
        public PreparedPatches Prepare(string modName, IReadOnlyList<ModBinaryPatch> patches, string gameDirectory, string modDirectory = null)
        {
            var validationError = BinaryPatcher.Validate(modName, patches);
            if (validationError != null)
            {
                Log.Error(validationError);
                return null;
            }

            var prepared = new PreparedPatches { ModName = modName, ModDirectory = modDirectory };
            var contents = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var patch in patches)
            {
                var targets = ResolveTargets(modName, patch, gameDirectory, out var error);
                if (error != null)
                {
                    Log.Error(error);
                    return null;
                }

                foreach (var target in targets)
                {
                    var file = prepared.Files.FirstOrDefault(f => string.Equals(f.FullPath, target, StringComparison.OrdinalIgnoreCase));
                    if (file == null)
                    {
                        file = new PreparedFile { FullPath = target, DisplayName = RestoreFile.ToStoredPath(gameDirectory, target) };
                        var data = ReadFile(modName, patch, file.DisplayName, target);
                        if (data == null)
                        {
                            return null;
                        }
                        file.ShaBefore = BinaryPatcher.Sha256(data);
                        file.Data = data;
                        prepared.Files.Add(file);
                    }

                    var result = BinaryPatcher.Apply(file.Data, file.DisplayName, modName, new[] { patch }, PreviousEdits(target, file), path => ReadModFile(modDirectory, path));
                    if (!result.IsSuccess)
                    {
                        Log.Error(result.Error);
                        return null;
                    }
                    file.Data = result.Data;
                    file.Edits.AddRange(result.Edits);
                    file.Patches.Add(patch);
                }
            }
            return prepared;
        }

        /// <summary>
        /// Writes checked patches (after the files of the mod were copied). The first change of a file creates the backup
        /// copy (_copy) and the entry in restore.dm. Files are replaced via a temporary file. Errors are logged.
        /// </summary>
        /// <returns>false if a file could not be written</returns>
        public bool Write(PreparedPatches prepared, string gameDirectory)
        {
            foreach (var file in prepared.Files)
            {
                byte[] current;
                try
                {
                    current = File.ReadAllBytes(file.FullPath);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Error($"Mod \"{prepared.ModName}\": cannot read \"{file.DisplayName}\". Please close the game and try again.", ex);
                    return false;
                }

                var data = file.Data;
                var edits = file.Edits;
                if (BinaryPatcher.Sha256(current) != file.ShaBefore)
                {
                    // changed after the check (e.g. the mod brings the file itself): patch the new content
                    var result = BinaryPatcher.Apply(current, file.DisplayName, prepared.ModName, file.Patches, PreviousEdits(file.FullPath, null),
                        path => ReadModFile(prepared.ModDirectory, path));
                    if (!result.IsSuccess)
                    {
                        Log.Error(result.Error);
                        return false;
                    }
                    data = result.Data;
                    edits = result.Edits;
                }

                var copyPath = file.FullPath + ModdingService.CopyFileSuffix;
                try
                {
                    if (!_files.TryGetValue(file.FullPath, out var state))
                    {
                        state = new FileState();
                        if (File.Exists(copyPath))
                        {
                            // e.g. the mod replaced the file: the copy holds the original
                            state.OriginalSha256 = BinaryPatcher.Sha256(File.ReadAllBytes(copyPath));
                        }
                        else
                        {
                            state.OriginalSha256 = BinaryPatcher.Sha256(current);
                            File.Copy(file.FullPath, copyPath, true);
                            RestoreFile.Append(gameDirectory, Path.Combine(gameDirectory, Paths.RestoreFileName), "res", file.FullPath);
                        }
                        _files[file.FullPath] = state;
                    }

                    WriteAllBytesAtomic(file.FullPath, data);
                    state.Edits.AddRange(edits);
                    state.PatchedSha256 = BinaryPatcher.Sha256(data);
                    Save(gameDirectory);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Error($"Mod \"{prepared.ModName}\": cannot write \"{file.DisplayName}\". Please close the game and try again.", ex);
                    return false;
                }

                foreach (var patch in file.Patches)
                {
                    Log.Info($"Mod \"{prepared.ModName}\": applied binary patch \"{patch.Id}\"{Description(patch)} to \"{file.DisplayName}\" ({edits.Count(e => e.Patch == patch.Id)} changes)");
                }
            }
            return true;
        }

        /// <summary>
        /// Forgets the patches of a file that a later mod replaced or changed (they are lost).
        /// </summary>
        public void Forget(string fileFullPath, string gameDirectory)
        {
            if (_files.Remove(fileFullPath))
            {
                Save(gameDirectory);
            }
        }

        /// <summary>
        /// Replaces a file via a temporary file in the same directory.
        /// </summary>
        public static void WriteAllBytesAtomic(string path, byte[] data)
        {
            var temporaryPath = path + ".tmp";
            try
            {
                File.WriteAllBytes(temporaryPath, data);
                File.Move(temporaryPath, path, true);
            }
            catch
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception)
                {
                    //the original error is more important
                }
                throw;
            }
        }

        private void Save(string gameDirectory)
        {
            var restoreFile = new PatchRestoreFile();
            foreach (var pair in _files)
            {
                restoreFile.Files[PatchRestoreFile.ToKey(gameDirectory, pair.Key)] = new PatchRestoreFile.FileEntry
                {
                    OriginalSha256 = pair.Value.OriginalSha256,
                    PatchedSha256 = pair.Value.PatchedSha256,
                    Edits = pair.Value.Edits.Select(PatchRestoreFile.EditEntry.From).ToList(),
                };
            }
            restoreFile.Write(gameDirectory);
        }

        private List<AppliedEdit> PreviousEdits(string fullPath, PreparedFile file)
        {
            var edits = new List<AppliedEdit>();
            if (_files.TryGetValue(fullPath, out var state))
            {
                edits.AddRange(state.Edits);
            }
            if (file != null)
            {
                edits.AddRange(file.Edits);
            }
            return edits;
        }

        private static string Description(ModBinaryPatch patch)
        {
            var description = patch.Description?.getString("en");
            return string.IsNullOrWhiteSpace(description) ? "" : $" ({description})";
        }

        private static byte[] ReadFile(string modName, ModBinaryPatch patch, string displayName, string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error($"Mod \"{modName}\", binary patch \"{patch.Id}\": cannot read \"{displayName}\". Please close the game and try again.", ex);
                return null;
            }
        }

        /// <summary>
        /// "$gameExe": every existing game executable, otherwise a path inside the game directory.
        /// </summary>
        private static List<string> ResolveTargets(string modName, ModBinaryPatch patch, string gameDirectory, out string error)
        {
            var prefix = $"Mod \"{modName}\", binary patch \"{patch.Id}\"";
            error = null;

            if (string.Equals(patch.File.Trim(), ModBinaryPatch.GameExecutablePlaceholder, StringComparison.OrdinalIgnoreCase))
            {
                var executables = Paths.FindGameExecutables(gameDirectory);
                if (executables.Count == 0)
                {
                    error = $"{prefix}: none of {string.Join(", ", Paths.DigglesExecutableNames)} exists in \"{gameDirectory}\"";
                }
                return executables;
            }

            var path = ResolveRelativeFile(gameDirectory, patch.File, out var outside);
            if (outside)
            {
                error = $"{prefix}: the file \"{patch.File}\" is not a path inside of the game directory";
                return null;
            }
            if (path == null)
            {
                error = $"{prefix}: the file \"{patch.File}\" does not exist in \"{gameDirectory}\"";
                return null;
            }
            return new List<string> { path };
        }

        /// <summary>
        /// The parts of a relative path, or null if it is empty, rooted or leaves its directory ("..", ":").
        /// </summary>
        public static List<string> SplitRelativePath(string relativePath)
        {
            var segments = relativePath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".").ToList();
            if (segments.Count == 0 || Path.IsPathRooted(relativePath) || relativePath.StartsWith("/") || relativePath.StartsWith("\\")
                || segments.Any(s => s == ".." || s.Contains(':')))
            {
                return null;
            }
            return segments;
        }

        /// <summary>
        /// Finds a file by a relative path ignoring the case of the names.
        /// </summary>
        /// <param name="outside">true if the path is not inside of the directory</param>
        /// <returns>The full path, or null if the file does not exist.</returns>
        private static string ResolveRelativeFile(string baseDirectory, string relativePath, out bool outside)
        {
            var segments = SplitRelativePath(relativePath);
            outside = segments == null;
            if (outside)
            {
                return null;
            }
            var directory = baseDirectory;
            for (var i = 0; i < segments.Count - 1 && directory != null; i++)
            {
                directory = Paths.FindDirectory(directory, segments[i]);
            }
            return directory == null ? null : Paths.FindFile(directory, segments[segments.Count - 1]);
        }

        private static byte[] ReadModFile(string modDirectory, string relativePath)
        {
            var path = modDirectory == null ? null : ResolveRelativeFile(modDirectory, relativePath, out _);
            return path == null ? null : File.ReadAllBytes(path);
        }

        /// <summary>
        /// Lower case path with "/" as separator, to compare paths of "replaceFile" with files of the mod.
        /// </summary>
        public static string NormalizeModPath(string relativePath)
        {
            return string.Join("/", relativePath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".")).ToLowerInvariant();
        }

        /// <summary>
        /// True if the file of the mod is used by "replaceFile" (such a file is no game file and must not be copied).
        /// </summary>
        public static bool IsReplaceFile(IEnumerable<ModBinaryPatch> patches, string relativePathInMod)
        {
            var normalized = NormalizeModPath(relativePathInMod);
            return patches.Where(p => p?.Edits != null).SelectMany(p => p.Edits)
                .Any(e => !string.IsNullOrWhiteSpace(e?.ReplaceFile) && NormalizeModPath(e.ReplaceFile) == normalized);
        }
    }
}
