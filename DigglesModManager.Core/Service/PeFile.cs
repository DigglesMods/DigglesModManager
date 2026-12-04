using DigglesModManager.Model;
using System;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Text;

namespace DigglesModManager.Service
{
    /// <summary>
    /// Sections and string references of a PE file (exe, dll) in memory.
    /// </summary>
    public sealed class PeFile
    {
        private readonly byte[] _data;
        private readonly PEHeaders _headers;

        private PeFile(byte[] data, PEHeaders headers)
        {
            _data = data;
            _headers = headers;
        }

        /// <returns>null if the data is not a PE file</returns>
        public static PeFile TryParse(byte[] data)
        {
            try
            {
                var headers = new PEHeaders(new MemoryStream(data));
                return headers.PEHeader == null ? null : new PeFile(data, headers);
            }
            catch (Exception ex) when (ex is BadImageFormatException || ex is IOException || ex is ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// The bytes of a section in the file (the first one with this name).
        /// </summary>
        public bool TryGetSection(string name, out int start, out int length)
        {
            foreach (var section in _headers.SectionHeaders)
            {
                if (string.Equals(section.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return TryGetRawRange(section, out start, out length);
                }
            }
            start = length = 0;
            return false;
        }

        /// <summary>
        /// The area around the code that references a string of the file: the string is searched in the whole file
        /// (it has to occur once), then its address in the code sections (it has to occur once, or the reference is chosen).
        /// </summary>
        /// <param name="start">First byte of the area (in the file).</param>
        /// <param name="length">Length of the area, limited to the code section of the reference.</param>
        /// <param name="description">What was found, for messages.</param>
        public bool TryGetAnchorArea(ModBinaryAnchor anchor, out int start, out int length, out string description, out string error)
        {
            start = length = 0;
            description = null;

            var text = Encoding.Latin1.GetBytes(anchor.Text + "\0");
            var stringOffsets = FindAll(_data, text);
            if (stringOffsets.Length != 1)
            {
                error = $"the anchor string \"{anchor.Text}\" was found {stringOffsets.Length} times, but once is expected";
                return false;
            }
            if (!TryGetRva(stringOffsets[0], out var rva))
            {
                error = $"the anchor string \"{anchor.Text}\" is not in a section of the file";
                return false;
            }

            var is64 = _headers.PEHeader.Magic == PEMagic.PE32Plus;
            var imageBase = _headers.PEHeader.ImageBase;
            var pointer = is64 ? BitConverter.GetBytes(imageBase + rva) : BitConverter.GetBytes((uint)(imageBase + rva));

            var references = new System.Collections.Generic.List<(int Offset, int SectionStart, int SectionLength)>();
            foreach (var section in _headers.SectionHeaders.Where(s => (s.SectionCharacteristics & (SectionCharacteristics.MemExecute | SectionCharacteristics.ContainsCode)) != 0))
            {
                if (!TryGetRawRange(section, out var sectionStart, out var sectionLength))
                {
                    continue;
                }
                foreach (var offset in FindAll(_data.AsSpan(sectionStart, sectionLength).ToArray(), pointer))
                {
                    references.Add((sectionStart + offset, sectionStart, sectionLength));
                }
            }

            var index = anchor.Reference.GetValueOrDefault(1) - 1;
            if (references.Count == 0 || (anchor.Reference == null && references.Count != 1) || index < 0 || index >= references.Count)
            {
                error = anchor.Reference == null
                    ? $"the code references the anchor string \"{anchor.Text}\" {references.Count} times, but once is expected (use \"reference\" to choose one)"
                    : $"the code references the anchor string \"{anchor.Text}\" {references.Count} times, there is no reference {anchor.Reference}";
                return false;
            }

            var reference = references[index];
            start = Math.Max(reference.SectionStart, reference.Offset - anchor.Before);
            var end = Math.Min(reference.SectionStart + reference.SectionLength, reference.Offset + anchor.After);
            length = Math.Max(0, end - start);
            description = $"near the reference to \"{anchor.Text}\" at offset 0x{reference.Offset:x}";
            error = null;
            return true;
        }

        private bool TryGetRawRange(SectionHeader section, out int start, out int length)
        {
            start = section.PointerToRawData;
            length = section.SizeOfRawData;
            if (start < 0 || start >= _data.Length)
            {
                length = 0;
                return false;
            }
            length = Math.Min(length, _data.Length - start);
            return length > 0;
        }

        private bool TryGetRva(int fileOffset, out ulong rva)
        {
            foreach (var section in _headers.SectionHeaders)
            {
                if (fileOffset >= section.PointerToRawData && fileOffset < section.PointerToRawData + section.SizeOfRawData)
                {
                    rva = (ulong)(section.VirtualAddress + (fileOffset - section.PointerToRawData));
                    return true;
                }
            }
            rva = 0;
            return false;
        }

        private static int[] FindAll(byte[] data, byte[] pattern)
        {
            var offsets = new System.Collections.Generic.List<int>();
            var position = 0;
            while (position <= data.Length - pattern.Length)
            {
                var index = data.AsSpan(position).IndexOf(pattern);
                if (index < 0)
                {
                    break;
                }
                offsets.Add(position + index);
                position += index + 1;
            }
            return offsets.ToArray();
        }
    }
}
