/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Extensions;

namespace Klocman.Tools
{
    internal static class StringTools
    {
        public static IEnumerable<char> InvalidPathChars => Path.GetInvalidPathChars();

        public static IReadOnlyList<string> NewLineChars { get; } = Array.AsReadOnly(new[] { "\r\n", "\n", "\r" });

        public static string StripStringFromVersionNumber(string input)
        {
            if (input == null)
                return string.Empty;

            int previousLen;
            do
            {
                previousLen = input.Length;

                input = input.Trim();

                if (input.Length == 0)
                    return string.Empty;

                if (input.EndsWith(")", StringComparison.Ordinal))
                {
                    var bracketLocation = input.LastIndexOf('(');
                    if (bracketLocation > 4)
                    {
                        input = input.Substring(0, bracketLocation).TrimEnd();
                    }
                }

                input = input.ExtendedTrimEndAny(
                    new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", ".", ",", "-", "_" },
                    StringComparison.InvariantCultureIgnoreCase).TrimEnd();

                if (input.EndsWith(" v", StringComparison.InvariantCultureIgnoreCase))
                    input = input.Substring(0, input.Length - 2);

                input = input.ExtendedTrimEndAny(new[] { "Application", "Helper", " v", " CE" },
                    StringComparison.InvariantCultureIgnoreCase);

                input = input.TrimEnd();
            } while (previousLen != input.Length);

            return input;
        }

        public static string ReplaceNonCharacters(string input, char replacement)
        {
            var sb = new StringBuilder(input.Length);
            for (var i = 0; i < input.Length; i++)
            {
                if (char.IsSurrogatePair(input, i))
                {
                    int c = char.ConvertToUtf32(input, i);
                    i++;
                    if (IsValidCodePoint(c))
                        sb.Append(char.ConvertFromUtf32(c));
                    else
                        sb.Append(replacement);
                }
                else
                {
                    char c = input[i];
                    if (IsValidCodePoint(c))
                        sb.Append(c);
                    else
                        sb.Append(replacement);
                }
            }
            return sb.ToString();
        }

        private static bool IsValidCodePoint(int point)
        {
            return point < 0xfdd0 || point >= 0xfdf0 && (point & 0xffff) != 0xffff && (point & 0xfffe) != 0xfffe && point <= 0x10ffff;
        }
    }
}
