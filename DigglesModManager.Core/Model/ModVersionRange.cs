using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DigglesModManager.Model
{
    /// <summary>
    /// A version range in npm/semver style (like in Fabric mods), e.g. "&gt;=1.6", "&gt;=1.6 &lt;2.0", "^1.6", "~1.6",
    /// "1.6.x", "*" or "&gt;=1.0 &lt;1.3 || &gt;=1.5".
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>comparators: "&gt;=1.6", "&gt;1.6", "&lt;2.0", "&lt;=1.9", "=1.6.1" or just "1.6.1" (exactly this version)</item>
    /// <item>"^1.6" = "&gt;=1.6 &lt;2.0" (the first non-zero component stays the same: "^0.3" = "&gt;=0.3 &lt;0.4")</item>
    /// <item>"~1.6" = "&gt;=1.6 &lt;1.7", "~1" = "&gt;=1 &lt;2"</item>
    /// <item>wildcards: "1.6.x" = "&gt;=1.6 &lt;1.7", "1.x" = "&gt;=1 &lt;2", "*" = any version</item>
    /// <item>a space means AND, "||" means OR</item>
    /// </list>
    /// </remarks>
    public sealed class ModVersionRange
    {
        private enum Operator
        {
            GreaterOrEqual, Greater, LessOrEqual, Less, Equal
        }

        private sealed class Comparator
        {
            public Operator Op;
            public ModVersion Version;

            public bool IsSatisfiedBy(ModVersion version)
            {
                var result = version.CompareTo(Version);
                switch (Op)
                {
                    case Operator.GreaterOrEqual: return result >= 0;
                    case Operator.Greater: return result > 0;
                    case Operator.LessOrEqual: return result <= 0;
                    case Operator.Less: return result < 0;
                    default: return result == 0;
                }
            }
        }

        // one or more comparators, each with an optional operator and a version (pattern)
        private static readonly Regex ComparatorSetRegex = new Regex(
            @"^\s*(?:(?<op>>=|<=|>|<|=|\^|~)?\s*(?<version>[vV]?[0-9xX*]+(?:\.[0-9xX*]+)*)\s*)+$",
            RegexOptions.CultureInvariant);

        // alternatives (||), each alternative is a list of comparators that all have to match (AND)
        private readonly List<List<Comparator>> _alternatives;

        private ModVersionRange(string text, List<List<Comparator>> alternatives)
        {
            Text = text;
            _alternatives = alternatives;
        }

        /// <summary>
        /// The range as written in the config.json.
        /// </summary>
        public string Text { get; }

        public override string ToString() => Text;

        /// <summary>
        /// Checks if the given version lies within this range.
        /// </summary>
        public bool IsSatisfiedBy(ModVersion version)
        {
            if (version == null)
            {
                throw new ArgumentNullException(nameof(version));
            }
            return _alternatives.Any(comparators => comparators.All(c => c.IsSatisfiedBy(version)));
        }

        /// <summary>
        /// Parses a version range.
        /// </summary>
        /// <param name="text">the range</param>
        /// <param name="range">the parsed range or null</param>
        /// <returns>false, if the text is empty or not a valid range</returns>
        public static bool TryParse(string text, out ModVersionRange range)
        {
            range = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            var alternatives = new List<List<Comparator>>();
            foreach (var alternative in text.Split(new[] { "||" }, StringSplitOptions.None))
            {
                var match = ComparatorSetRegex.Match(alternative);
                if (!match.Success)
                {
                    return false;
                }
                var comparators = new List<Comparator>();
                var ops = match.Groups["op"].Captures;
                var versions = match.Groups["version"].Captures;
                for (var i = 0; i < versions.Count; i++)
                {
                    // the operator group only has captures for comparators with an operator: find the one of this version
                    var versionCapture = versions[i];
                    var previousEnd = i > 0 ? versions[i - 1].Index + versions[i - 1].Length : 0;
                    var op = ops.Cast<Capture>()
                        .FirstOrDefault(c => c.Index >= previousEnd && c.Index < versionCapture.Index)?.Value ?? "";
                    if (!AddComparators(op, versionCapture.Value, comparators))
                    {
                        return false;
                    }
                }
                alternatives.Add(comparators);
            }
            range = new ModVersionRange(text.Trim(), alternatives);
            return true;
        }

        /// <summary>
        /// Parses a version pattern like "1.6", "v1.6.1", "1.6.x" or "*".
        /// </summary>
        /// <param name="fixedComponents">the components before the first wildcard</param>
        /// <param name="hasWildcard">true, if the pattern ends with wildcards</param>
        private static bool TryParsePattern(string pattern, out int[] fixedComponents, out bool hasWildcard)
        {
            fixedComponents = null;
            hasWildcard = false;
            if (pattern.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                pattern = pattern.Substring(1);
            }
            var components = new List<int>();
            foreach (var part in pattern.Split('.'))
            {
                if (part == "x" || part == "X" || part == "*")
                {
                    hasWildcard = true;
                    continue;
                }
                // numbers after a wildcard ("1.x.3") are not allowed
                if (hasWildcard || !part.All(c => c >= '0' && c <= '9') || !int.TryParse(part, out var number))
                {
                    return false;
                }
                components.Add(number);
            }
            fixedComponents = components.ToArray();
            return true;
        }

        /// <summary>
        /// The smallest version that is greater than all versions starting with the given components up to the given index,
        /// e.g. (1.6.1, 1) =&gt; 1.7
        /// </summary>
        private static ModVersion NextAt(int[] components, int index)
        {
            var next = components.Take(index + 1).ToArray();
            next[index]++;
            return new ModVersion(next);
        }

        private static bool AddComparators(string op, string pattern, List<Comparator> comparators)
        {
            if (!TryParsePattern(pattern, out var fixedComponents, out var hasWildcard))
            {
                return false;
            }
            var n = fixedComponents.Length;
            var version = n > 0 ? new ModVersion(fixedComponents) : null;

            void Add(Operator o, ModVersion v) => comparators.Add(new Comparator { Op = o, Version = v });

            switch (op)
            {
                case "":
                case "=":
                    if (n == 0)
                    {
                        return true; // any version
                    }
                    if (hasWildcard)
                    {
                        Add(Operator.GreaterOrEqual, version);
                        Add(Operator.Less, NextAt(fixedComponents, n - 1));
                    }
                    else
                    {
                        Add(Operator.Equal, version);
                    }
                    return true;
                case ">=":
                    if (n > 0)
                    {
                        Add(Operator.GreaterOrEqual, version);
                    }
                    return true;
                case ">":
                    if (n == 0)
                    {
                        return false; // ">*" would match nothing
                    }
                    if (hasWildcard)
                    {
                        Add(Operator.GreaterOrEqual, NextAt(fixedComponents, n - 1));
                    }
                    else
                    {
                        Add(Operator.Greater, version);
                    }
                    return true;
                case "<":
                    if (n == 0)
                    {
                        return false; // "<*" would match nothing
                    }
                    Add(Operator.Less, version);
                    return true;
                case "<=":
                    if (n == 0)
                    {
                        return true;
                    }
                    if (hasWildcard)
                    {
                        Add(Operator.Less, NextAt(fixedComponents, n - 1));
                    }
                    else
                    {
                        Add(Operator.LessOrEqual, version);
                    }
                    return true;
                case "^":
                    if (n == 0)
                    {
                        return true;
                    }
                    {
                        // the first non-zero component must stay the same
                        var index = Array.FindIndex(fixedComponents, c => c != 0);
                        if (index < 0)
                        {
                            index = n - 1;
                        }
                        Add(Operator.GreaterOrEqual, version);
                        Add(Operator.Less, NextAt(fixedComponents, index));
                    }
                    return true;
                case "~":
                    if (n == 0)
                    {
                        return true;
                    }
                    Add(Operator.GreaterOrEqual, version);
                    Add(Operator.Less, NextAt(fixedComponents, Math.Min(1, n - 1)));
                    return true;
                default:
                    return false;
            }
        }
    }
}
