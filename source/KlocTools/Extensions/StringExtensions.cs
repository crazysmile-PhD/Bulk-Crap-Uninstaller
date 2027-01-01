#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Klocman.Extensions
{
    internal static class StringExtensions
    {
        private static readonly string[] LineBreaks = ["\r\n", "\n", "\r"];

        public static string[] SplitNewlines(this string value, StringSplitOptions options)
        {
            return value.Split(LineBreaks, options);
        }

        public static string Append(this string value, params string[] append)
        {
            return String.Concat(value, String.Concat(append));
        }

        public static string AppendIf(this string value, bool expression, params string[] append)
        {
            return expression ? String.Concat(value, String.Concat(append)) : value;
        }

        public static bool ContainsAny(this string s, IEnumerable<string> items, StringComparison comparisonType)
        {
            return items.Any(item => s.Contains(item, comparisonType));
        }

        public static bool IsNotEmpty([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] this string? input) =>
            !string.IsNullOrEmpty(input);
    }
}
