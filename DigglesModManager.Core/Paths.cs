using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DigglesModManager
{
    /// <summary>
    /// Holds several constant file-paths and directory names.
    /// </summary>
    public static class Paths
    {
        private static string _exePath = Path.GetFullPath(".");

        /// <summary>
        /// The game directory (containing Diggles.exe/Wiggles.exe). Always an absolute path.
        /// </summary>
        public static string ExePath
        {
            get => _exePath;
            set => _exePath = Path.GetFullPath(value);
        }

        /// <summary>
        /// The directory containing the mod directory (normally the game directory).
        /// </summary>
        public static string ModPath => ExePath;
        public static string ModDirectoryName = "Mods";
        public static string[] DigglesExecutableNames = { "Diggles.exe", "Wiggles.exe" };
        public static string DataPath => $"{ExePath}\\Data";

        //.dm
        public static string RestoreFileName = "restore.dm";
        public static string PatchRestoreFileName = "restore-patches.json";

        //JSON
        public static string AppSettingsName = "diggles-mod-manager.json";
        public static string ModConfigName = "config.json";

        //log
        public static string LogFileName = "diggles-mod-manager.log";

        /// <summary>
        /// Checks if the given directory contains the game executable.
        /// </summary>
        public static bool IsGameDirectory(string directory)
        {
            return DigglesExecutableNames.Any(exe => File.Exists(Path.Combine(directory, exe)));
        }

        /// <summary>
        /// Full paths of the game executables (Diggles.exe, Wiggles.exe) that exist in the directory.
        /// </summary>
        public static List<string> FindGameExecutables(string directory)
        {
            var executables = new List<string>();
            foreach (var name in DigglesExecutableNames)
            {
                var path = FindFile(directory, name);
                if (path != null)
                {
                    executables.Add(path);
                }
            }
            return executables;
        }

        /// <summary>
        /// Finds a file ignoring the case of the name (an exact match is preferred). Null if it does not exist.
        /// </summary>
        public static string FindFile(string directory, string name)
        {
            return FindEntry(directory, name, false);
        }

        /// <summary>
        /// Finds a subdirectory ignoring the case of the name. Null if it does not exist.
        /// </summary>
        public static string FindDirectory(string directory, string name)
        {
            return FindEntry(directory, name, true);
        }

        private static string FindEntry(string directory, string name, bool isDirectory)
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }
            var exact = Path.Combine(directory, name);
            if (isDirectory ? Directory.Exists(exact) : File.Exists(exact))
            {
                return exact;
            }
            var entries = isDirectory ? Directory.EnumerateDirectories(directory) : Directory.EnumerateFiles(directory);
            return entries.FirstOrDefault(entry => string.Equals(Path.GetFileName(entry), name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Sets <see cref="ExePath"/> to the game directory: the current working directory if it contains the game,
        /// otherwise the directory of the mod manager executable (e.g. if a launcher like Lutris/Proton starts
        /// the mod manager with another working directory).
        /// </summary>
        /// <returns>true, if a game directory was found</returns>
        public static bool DetectGameDirectory()
        {
            var candidates = new[] { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrEmpty(candidate) && IsGameDirectory(candidate))
                {
                    ExePath = candidate;
                    return true;
                }
            }
            ExePath = Environment.CurrentDirectory;
            return false;
        }
    }
}
