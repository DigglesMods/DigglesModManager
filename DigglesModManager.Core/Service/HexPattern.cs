using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DigglesModManager.Service
{
    /// <summary>
    /// Bytes written as hex text ("C7 45 DC"), where "??" stands for any byte.
    /// </summary>
    public sealed class HexPattern
    {
        private readonly byte[] _bytes;
        private readonly bool[] _fixed;
        private readonly int _firstFixed;

        private HexPattern(byte[] bytes, bool[] isFixed)
        {
            _bytes = bytes;
            _fixed = isFixed;
            _firstFixed = Array.IndexOf(isFixed, true);
        }

        public int Length => _bytes.Length;

        /// <summary>
        /// False for "??".
        /// </summary>
        public bool IsFixed(int index) => _fixed[index];

        public byte ByteAt(int index) => _bytes[index];

        public bool HasFixedBytes => _firstFixed >= 0;

        public static bool TryParse(string text, out HexPattern pattern, out string error)
        {
            pattern = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "no bytes given";
                return false;
            }

            var tokens = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var bytes = new byte[tokens.Length];
            var isFixed = new bool[tokens.Length];
            for (var i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (token == "??")
                {
                    continue;
                }
                if (token.Length != 2 || !byte.TryParse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[i]))
                {
                    error = $"\"{token}\" is no hex byte (expected two hex digits like \"C7\" or \"??\")";
                    return false;
                }
                isFixed[i] = true;
            }

            pattern = new HexPattern(bytes, isFixed);
            error = null;
            return true;
        }

        /// <exception cref="FormatException">The text is not valid.</exception>
        public static HexPattern Parse(string text)
        {
            if (!TryParse(text, out var pattern, out var error))
            {
                throw new FormatException(error);
            }
            return pattern;
        }

        /// <summary>
        /// Start indexes of all occurrences (also overlapping ones).
        /// </summary>
        public List<int> FindAll(ReadOnlySpan<byte> data)
        {
            var matches = new List<int>();
            if (_bytes.Length == 0 || data.Length < _bytes.Length)
            {
                return matches;
            }

            var lastStart = data.Length - _bytes.Length;
            var position = 0;
            while (position <= lastStart)
            {
                var start = position;
                if (_firstFixed >= 0)
                {
                    var index = data.Slice(position + _firstFixed, lastStart - position + 1).IndexOf(_bytes[_firstFixed]);
                    if (index < 0)
                    {
                        break;
                    }
                    start = position + index;
                }
                if (MatchesAt(data, start))
                {
                    matches.Add(start);
                }
                position = start + 1;
            }
            return matches;
        }

        public bool MatchesAt(ReadOnlySpan<byte> data, int start)
        {
            if (start < 0 || start + _bytes.Length > data.Length)
            {
                return false;
            }
            for (var i = 0; i < _bytes.Length; i++)
            {
                if (_fixed[i] && data[start + i] != _bytes[i])
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Formats bytes as hex text like "C7 45 DC".
        /// </summary>
        public static string Format(ReadOnlySpan<byte> bytes)
        {
            var text = new StringBuilder(bytes.Length * 3);
            foreach (var value in bytes)
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }
                text.Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        /// <summary>
        /// Parses hex text without "??" into bytes.
        /// </summary>
        /// <exception cref="FormatException">The text is not valid or contains "??".</exception>
        public static byte[] ParseBytes(string text)
        {
            var pattern = Parse(text);
            var bytes = new byte[pattern.Length];
            for (var i = 0; i < bytes.Length; i++)
            {
                if (!pattern.IsFixed(i))
                {
                    throw new FormatException("\"??\" is not allowed here");
                }
                bytes[i] = pattern.ByteAt(i);
            }
            return bytes;
        }
    }
}
