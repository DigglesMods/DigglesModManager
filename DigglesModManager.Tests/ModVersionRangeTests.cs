using DigglesModManager.Model;
using Xunit;

namespace DigglesModManager.Tests
{
    public class ModVersionTests
    {
        private static ModVersion V(string text)
        {
            Assert.True(ModVersion.TryParse(text, out var version), $"'{text}' should be a valid version");
            return version;
        }

        [Theory]
        [InlineData("1.6", "1.6.0")]
        [InlineData("1", "1.0.0")]
        [InlineData("v1.6", "1.6")]
        [InlineData("V1.6.1", "1.6.1")]
        [InlineData(" 1.6 ", "1.6")]
        public void EqualVersions(string a, string b)
        {
            Assert.Equal(0, V(a).CompareTo(V(b)));
            Assert.Equal(V(a), V(b));
            Assert.Equal(V(a).GetHashCode(), V(b).GetHashCode());
        }

        [Theory]
        [InlineData("1.5", "1.6")]
        [InlineData("1.6", "1.6.1")]
        [InlineData("1.9", "1.10")]
        [InlineData("0.9.9", "1")]
        [InlineData("1.3", "1.6.1")]
        public void LessThan(string a, string b)
        {
            Assert.True(V(a) < V(b));
            Assert.True(V(b) > V(a));
            Assert.True(V(a).CompareTo(V(b)) < 0);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        [InlineData("v")]
        [InlineData("1.")]
        [InlineData(".1")]
        [InlineData("1..2")]
        [InlineData("1.6-beta")]
        [InlineData("1.x")]
        [InlineData("-1")]
        [InlineData("abc")]
        [InlineData("99999999999")]
        public void InvalidVersions(string text)
        {
            Assert.False(ModVersion.TryParse(text, out _));
        }

        [Fact]
        public void FromSystemVersionIgnoresRevision()
        {
            Assert.Equal(V("1.5.0"), ModVersion.FromSystemVersion(new System.Version(1, 5, 0, 12345)));
            Assert.Equal(V("1.5"), ModVersion.FromSystemVersion(new System.Version(1, 5)));
        }
    }

    public class ModVersionRangeTests
    {
        private static bool Matches(string range, string version)
        {
            Assert.True(ModVersionRange.TryParse(range, out var parsed), $"'{range}' should be a valid range");
            Assert.True(ModVersion.TryParse(version, out var parsedVersion));
            return parsed.IsSatisfiedBy(parsedVersion);
        }

        [Theory]
        // comparison operators
        [InlineData(">=1.6", "1.6", true)]
        [InlineData(">=1.6", "1.6.0", true)]
        [InlineData(">=1.6", "1.6.1", true)]
        [InlineData(">=1.6", "2.0", true)]
        [InlineData(">=1.6", "1.5.9", false)]
        [InlineData(">1.6", "1.6", false)]
        [InlineData(">1.6", "1.6.1", true)]
        [InlineData("<2.0", "1.9.9", true)]
        [InlineData("<2.0", "2", false)]
        [InlineData("<=1.9", "1.9.0", true)]
        [InlineData("<=1.9", "1.9.1", false)]
        [InlineData("=1.6.1", "1.6.1", true)]
        [InlineData("=1.6.1", "1.6.2", false)]
        [InlineData("1.6.1", "1.6.1", true)]
        [InlineData("1.6", "1.6.0", true)]
        [InlineData("1.6", "1.6.1", false)]
        [InlineData(">= 1.6", "1.6", true)]
        [InlineData("v1.6", "1.6", true)]
        [InlineData(">=v1.6", "1.5", false)]
        // AND
        [InlineData(">=1.6 <2.0", "1.6", true)]
        [InlineData(">=1.6 <2.0", "1.9.9", true)]
        [InlineData(">=1.6 <2.0", "2.0", false)]
        [InlineData(">=1.6 <2.0", "1.5", false)]
        [InlineData(">=0.3 <1.0", "0.3.0", true)]
        [InlineData(">=0.3   <1.0", "0.2", false)]
        // ^
        [InlineData("^1.6", "1.6", true)]
        [InlineData("^1.6", "1.9", true)]
        [InlineData("^1.6", "2.0", false)]
        [InlineData("^1.6", "1.5", false)]
        [InlineData("^0.3", "0.3.5", true)]
        [InlineData("^0.3", "0.4", false)]
        [InlineData("^0", "0.9", true)]
        [InlineData("^0", "1", false)]
        // ~
        [InlineData("~1.6", "1.6.9", true)]
        [InlineData("~1.6", "1.7", false)]
        [InlineData("~1.6", "1.5", false)]
        [InlineData("~1.6.1", "1.6.0", false)]
        [InlineData("~1.6.1", "1.6.5", true)]
        [InlineData("~1", "1.9", true)]
        [InlineData("~1", "2", false)]
        // wildcards
        [InlineData("1.6.x", "1.6", true)]
        [InlineData("1.6.x", "1.6.7", true)]
        [InlineData("1.6.x", "1.7", false)]
        [InlineData("1.6.*", "1.6.7", true)]
        [InlineData("1.x", "1.9", true)]
        [InlineData("1.X", "2.0", false)]
        [InlineData("1.x.x", "1.2.3", true)]
        [InlineData("*", "0.1", true)]
        [InlineData("x", "99", true)]
        [InlineData(">=1.x", "1.0", true)]
        [InlineData("<=1.x", "1.9", true)]
        [InlineData("<=1.x", "2.0", false)]
        [InlineData(">1.x", "1.9", false)]
        [InlineData(">1.x", "2.0", true)]
        [InlineData("<1.x", "0.9", true)]
        [InlineData("<1.x", "1.0", false)]
        // OR
        [InlineData(">=1.0 <1.3 || >=1.5", "1.2", true)]
        [InlineData(">=1.0 <1.3 || >=1.5", "1.3", false)]
        [InlineData(">=1.0 <1.3 || >=1.5", "1.4", false)]
        [InlineData(">=1.0 <1.3 || >=1.5", "1.5", true)]
        [InlineData("1.2||1.4", "1.4", true)]
        public void Matching(string range, string version, bool expected)
        {
            Assert.Equal(expected, Matches(range, version));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(">=")]
        [InlineData("=>1.6")]
        [InlineData(">>1.6")]
        [InlineData("1.6-beta")]
        [InlineData("1.x.3")]
        [InlineData("1..6")]
        [InlineData(">=1.6 ||")]
        [InlineData("|| >=1.6")]
        [InlineData(">=1.6 | <2")]
        [InlineData(">=1.6,<2.0")]
        [InlineData(">*")]
        [InlineData("<*")]
        [InlineData("latest")]
        [InlineData("^")]
        public void InvalidRanges(string range)
        {
            Assert.False(ModVersionRange.TryParse(range, out var parsed));
            Assert.Null(parsed);
        }

        [Fact]
        public void TextIsKept()
        {
            Assert.True(ModVersionRange.TryParse("  >=1.6 <2.0 ", out var range));
            Assert.Equal(">=1.6 <2.0", range.ToString());
        }
    }
}
