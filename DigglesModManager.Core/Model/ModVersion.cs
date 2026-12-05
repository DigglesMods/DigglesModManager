using System;
using System.Collections.Generic;
using System.Linq;

namespace DigglesModManager.Model
{
    /// <summary>
    /// A version number like "1.6" or "v1.6.1" (as in the "version" field of a mod's config.json).
    /// Versions are compared numerically, component by component. Missing components count as 0, so "1.6" equals "1.6.0".
    /// A leading "v" is ignored. Pre-release tags ("1.6-beta") are not supported.
    /// </summary>
    public sealed class ModVersion : IComparable<ModVersion>, IEquatable<ModVersion>
    {
        private readonly int[] _components;

        public ModVersion(params int[] components)
        {
            if (components == null || components.Length == 0 || components.Any(c => c < 0))
            {
                throw new ArgumentException("A version needs at least one non-negative component.", nameof(components));
            }
            _components = (int[])components.Clone();
        }

        /// <summary>
        /// The components as given (e.g. [1, 6] for "1.6").
        /// </summary>
        public IReadOnlyList<int> Components => _components;

        /// <summary>
        /// Returns the component at the given index (0 if the version has less components).
        /// </summary>
        public int this[int index] => index < _components.Length ? _components[index] : 0;

        /// <summary>
        /// Parses a version like "1.6", "1.6.1" or "v1.6". Returns false for null, empty or invalid input.
        /// </summary>
        public static bool TryParse(string text, out ModVersion version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            text = text.Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(1);
            }
            var parts = text.Split('.');
            var components = new int[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || !parts[i].All(c => c >= '0' && c <= '9')
                    || !int.TryParse(parts[i], out components[i]))
                {
                    return false;
                }
            }
            version = new ModVersion(components);
            return true;
        }

        /// <summary>
        /// Creates a version from a .NET version (major.minor.build, the revision is ignored).
        /// </summary>
        public static ModVersion FromSystemVersion(Version version)
        {
            return new ModVersion(version.Major, version.Minor, Math.Max(version.Build, 0));
        }

        public int CompareTo(ModVersion other)
        {
            if (other is null)
            {
                return 1;
            }
            var length = Math.Max(_components.Length, other._components.Length);
            for (var i = 0; i < length; i++)
            {
                var result = this[i].CompareTo(other[i]);
                if (result != 0)
                {
                    return result;
                }
            }
            return 0;
        }

        public bool Equals(ModVersion other) => CompareTo(other) == 0;

        public override bool Equals(object obj) => obj is ModVersion other && Equals(other);

        public override int GetHashCode()
        {
            // trailing zeros do not change the version
            var length = _components.Length;
            while (length > 1 && _components[length - 1] == 0)
            {
                length--;
            }
            var hash = 17;
            for (var i = 0; i < length; i++)
            {
                hash = hash * 31 + _components[i];
            }
            return hash;
        }

        public static bool operator <(ModVersion a, ModVersion b) => Compare(a, b) < 0;
        public static bool operator >(ModVersion a, ModVersion b) => Compare(a, b) > 0;
        public static bool operator <=(ModVersion a, ModVersion b) => Compare(a, b) <= 0;
        public static bool operator >=(ModVersion a, ModVersion b) => Compare(a, b) >= 0;

        private static int Compare(ModVersion a, ModVersion b)
        {
            if (a is null)
            {
                return b is null ? 0 : -1;
            }
            return a.CompareTo(b);
        }

        public override string ToString() => string.Join(".", _components);
    }
}
