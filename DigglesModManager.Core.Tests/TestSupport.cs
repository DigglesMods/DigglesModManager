using DigglesModManager.Model;
using DigglesModManager.Service;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace DigglesModManager.Tests
{
    public sealed class TempGame : IDisposable
    {
        public const string MaskFind = "C7 45 DC 00 10 00 00";
        public const string MaskReplace = "?? ?? ?? 00 00 01 00";

        private readonly string _oldExePath;

        public string Directory { get; }

        public TempGame()
        {
            _oldExePath = Paths.ExePath;
            Directory = System.IO.Directory.CreateTempSubdirectory("dmm-test-").FullName;
            Paths.ExePath = Directory;
            Log.Configure();
        }

        public void Dispose()
        {
            Paths.ExePath = _oldExePath;
            System.IO.Directory.Delete(Directory, true);
        }

        public string PathOf(string relativePath) => Path.Combine(Directory, relativePath);

        public string WriteFile(string relativePath, byte[] data)
        {
            var path = PathOf(relativePath);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, data);
            return path;
        }

        public static string RestoreDmPathOfModdingService => $"{Paths.ExePath}\\{Paths.RestoreFileName}";

        // ModdingService builds the path of restore.dm with a backslash, which is part of the file name on Linux
        public void MakeRestoreDmFindableByModdingService()
        {
            var path = PathOf(Paths.RestoreFileName);
            if (path != RestoreDmPathOfModdingService && File.Exists(path))
            {
                File.Move(path, RestoreDmPathOfModdingService, true);
            }
        }

        public static byte[] FakeExe(int length = 4096, int maskOffset = 1000)
        {
            var data = new byte[length];
            new Random(42).NextBytes(data);
            for (var i = 0; i < data.Length; i++)
            {
                if (data[i] == 0xC7) data[i] = 0xC6;
            }
            HexPattern.ParseBytes(MaskFind).CopyTo(data, maskOffset);
            return data;
        }

        public static ModBinaryPatch Patch(string id, string file, string find, string replace, int count = 1)
        {
            return new ModBinaryPatch
            {
                Id = id,
                File = file,
                Description = new ModTranslationString("test patch " + id),
                Edits = new List<ModBinaryEdit> { new ModBinaryEdit { Find = find, Replace = replace, Count = count } },
            };
        }

        public static ModBinaryPatch MaskPatch(string id = "mask-blend-256", string file = ModBinaryPatch.GameExecutablePlaceholder)
        {
            return Patch(id, file, MaskFind, MaskReplace);
        }

        public static byte[] With(byte[] data, int offset, params byte[] bytes)
        {
            var copy = (byte[])data.Clone();
            bytes.CopyTo(copy, offset);
            return copy;
        }
    }
}
