using DigglesModManager.Service;
using System;
using Xunit;

namespace DigglesModManager.Tests
{
    public class HexPatternTests
    {
        [Fact]
        public void Parse_ReadsBytesAndPlaceholders()
        {
            var pattern = HexPattern.Parse("C7  45\tdc ?? 00");

            Assert.Equal(5, pattern.Length);
            Assert.True(pattern.IsFixed(0));
            Assert.Equal(0xC7, pattern.ByteAt(0));
            Assert.Equal(0xDC, pattern.ByteAt(2));
            Assert.False(pattern.IsFixed(3));
            Assert.True(pattern.HasFixedBytes);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("C7 4")]
        [InlineData("C7 456")]
        [InlineData("C7 GG")]
        [InlineData("C7 ?")]
        [InlineData("0xC7")]
        [InlineData("C7,45")]
        public void TryParse_RejectsInvalidText(string text)
        {
            Assert.False(HexPattern.TryParse(text, out var pattern, out var error));
            Assert.Null(pattern);
            Assert.False(string.IsNullOrEmpty(error));
        }

        [Fact]
        public void FindAll_FindsAllOccurrencesInOrder()
        {
            var data = new byte[] { 1, 2, 3, 9, 1, 2, 3, 1, 2 };

            Assert.Equal(new[] { 0, 4 }, HexPattern.Parse("01 02 03").FindAll(data));
        }

        [Fact]
        public void FindAll_PlaceholderMatchesAnyByte()
        {
            var data = new byte[] { 0xE8, 0x11, 0x22, 0x33, 0x44, 0x90, 0xE8, 0xAA, 0xBB, 0xCC, 0xDD, 0x90, 0xE8, 0x00, 0x90 };

            Assert.Equal(new[] { 0, 6 }, HexPattern.Parse("E8 ?? ?? ?? ?? 90").FindAll(data));
        }

        [Fact]
        public void FindAll_PlaceholderAtTheStartIsAllowed()
        {
            var data = new byte[] { 7, 8, 9, 5, 6, 5, 6 };

            Assert.Equal(new[] { 2, 4 }, HexPattern.Parse("?? 05 06").FindAll(data));
        }

        [Fact]
        public void FindAll_FindsOverlappingOccurrences()
        {
            Assert.Equal(new[] { 0, 1, 2 }, HexPattern.Parse("00 00").FindAll(new byte[] { 0, 0, 0, 0 }));
        }

        [Fact]
        public void FindAll_FindsPatternAtTheStartAndAtTheEnd()
        {
            var data = new byte[] { 1, 2, 0, 0, 1, 2 };

            Assert.Equal(new[] { 0, 4 }, HexPattern.Parse("01 02").FindAll(data));
        }

        [Fact]
        public void FindAll_NoMatchAndTooShortData()
        {
            Assert.Empty(HexPattern.Parse("01 02").FindAll(new byte[] { 1, 3, 2 }));
            Assert.Empty(HexPattern.Parse("01 02 03").FindAll(new byte[] { 1, 2 }));
            Assert.Empty(HexPattern.Parse("01").FindAll(new byte[0]));
        }

        [Fact]
        public void FormatAndParseBytes_RoundTrip()
        {
            var bytes = new byte[] { 0x00, 0x10, 0xAB, 0xFF };

            Assert.Equal("00 10 AB FF", HexPattern.Format(bytes));
            Assert.Equal(bytes, HexPattern.ParseBytes("00 10 ab ff"));
            Assert.Equal("", HexPattern.Format(new byte[0]));
        }

        [Fact]
        public void ParseBytes_RejectsPlaceholders()
        {
            Assert.Throws<FormatException>(() => HexPattern.ParseBytes("00 ??"));
        }
    }
}
