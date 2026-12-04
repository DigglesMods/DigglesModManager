using DigglesModManager.Service;
using System;
using System.Text;

namespace DigglesModManager.Tests
{
    /// <summary>
    /// A small PE32 file with the sections .text (code) and .rdata (data), image base 0x400000.
    /// </summary>
    public static class TestPe
    {
        public const int ImageBase = 0x400000;
        public const int TextRaw = 0x400;
        public const int TextSize = 0x1000;
        public const int RdataRaw = TextRaw + TextSize;
        public const int RdataSize = 0x400;
        private const int TextRva = 0x1000;
        private const int RdataRva = 0x6000;

        public static byte[] Build()
        {
            var data = new byte[RdataRaw + RdataSize];
            Encoding.ASCII.GetBytes("MZ").CopyTo(data, 0);
            BitConverter.GetBytes(0x80).CopyTo(data, 0x3C);
            Encoding.ASCII.GetBytes("PE\0\0").CopyTo(data, 0x80);

            var coff = 0x84;
            BitConverter.GetBytes((ushort)0x14C).CopyTo(data, coff);
            BitConverter.GetBytes((ushort)2).CopyTo(data, coff + 2);
            BitConverter.GetBytes((ushort)0xE0).CopyTo(data, coff + 16);
            BitConverter.GetBytes((ushort)0x102).CopyTo(data, coff + 18);

            var optional = coff + 20;
            BitConverter.GetBytes((ushort)0x10B).CopyTo(data, optional);
            BitConverter.GetBytes(TextRva).CopyTo(data, optional + 16);
            BitConverter.GetBytes(TextRva).CopyTo(data, optional + 20);
            BitConverter.GetBytes(RdataRva).CopyTo(data, optional + 24);
            BitConverter.GetBytes(ImageBase).CopyTo(data, optional + 28);
            BitConverter.GetBytes(0x1000).CopyTo(data, optional + 32);
            BitConverter.GetBytes(0x200).CopyTo(data, optional + 36);
            BitConverter.GetBytes((ushort)4).CopyTo(data, optional + 40);
            BitConverter.GetBytes((ushort)4).CopyTo(data, optional + 48);
            BitConverter.GetBytes(RdataRva + 0x1000).CopyTo(data, optional + 56);
            BitConverter.GetBytes(0x400).CopyTo(data, optional + 60);
            BitConverter.GetBytes((ushort)2).CopyTo(data, optional + 68);
            BitConverter.GetBytes(16).CopyTo(data, optional + 92);

            WriteSection(data, optional + 0xE0, ".text", TextSize, TextRva, TextSize, TextRaw, 0x60000020);
            WriteSection(data, optional + 0xE0 + 40, ".rdata", RdataSize, RdataRva, RdataSize, RdataRaw, 0x40000040);
            return data;
        }

        private static void WriteSection(byte[] data, int position, string name, int virtualSize, int virtualAddress, int rawSize, int rawPointer, uint characteristics)
        {
            Encoding.ASCII.GetBytes(name).CopyTo(data, position);
            BitConverter.GetBytes(virtualSize).CopyTo(data, position + 8);
            BitConverter.GetBytes(virtualAddress).CopyTo(data, position + 12);
            BitConverter.GetBytes(rawSize).CopyTo(data, position + 16);
            BitConverter.GetBytes(rawPointer).CopyTo(data, position + 20);
            BitConverter.GetBytes(characteristics).CopyTo(data, position + 36);
        }

        /// <summary>
        /// Writes a string with terminator into .rdata and returns its address (as in code).
        /// </summary>
        public static uint PutString(byte[] data, int offsetInRdata, string text)
        {
            Encoding.Latin1.GetBytes(text + "\0").CopyTo(data, RdataRaw + offsetInRdata);
            return (uint)(ImageBase + RdataRva + offsetInRdata);
        }

        /// <summary>
        /// Writes "push address" (68 xx xx xx xx) into .text. The reference (the address) starts one byte after the offset.
        /// </summary>
        public static int PutReference(byte[] data, int offsetInText, uint address)
        {
            data[TextRaw + offsetInText] = 0x68;
            BitConverter.GetBytes(address).CopyTo(data, TextRaw + offsetInText + 1);
            return TextRaw + offsetInText + 1;
        }

        public static void PutInText(byte[] data, int offsetInText, string hex)
        {
            HexPattern.ParseBytes(hex).CopyTo(data, TextRaw + offsetInText);
        }
    }
}
