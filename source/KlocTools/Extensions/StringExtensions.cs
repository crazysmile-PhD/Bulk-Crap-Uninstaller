/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Klocman.Tools;

namespace Klocman.Extensions
{
    internal static class StringExtensions
    {
        private static readonly string[] LineBreaks = ["\r\n", "\n"];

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

        public static bool ContainsAll(this string s, IEnumerable<string> items, StringComparison comparisonType)
        {
            return items.All(item => s.Contains(item, comparisonType));
        }

        public static bool ContainsAny(this IEnumerable<char> s, IEnumerable<char> items)
        {
            return items.Any(s.Contains);
        }

        public static bool ContainsAny(this string s, IEnumerable<string> items, StringComparison comparisonType)
        {
            return items.Any(item => s.Contains(item, comparisonType));
        }

        public static string ExtendedTrimEndAny(this string s, IEnumerable<string> trimmers,
            StringComparison comparisonType)
        {
            if (String.IsNullOrEmpty(s))
                return String.Empty;

            var trimmerList = trimmers as IList<string> ?? trimmers.ToList();
            var resultStr = s.Trim().Trim(',', '.', ' ');
            var rerun = true;
            while (rerun)
            {
                rerun = false;
                foreach (var trimmer in trimmerList)
                {
                    if (!resultStr.EndsWith(trimmer, comparisonType)) continue;

                    var cutNum = resultStr.Length - trimmer.Length;

                    if (cutNum <= 0)
                        return String.Empty;

                    resultStr = resultStr.Substring(0, cutNum);
                    resultStr = resultStr.Trim().Trim(',', '.', ' ');
                    rerun = true;
                    break;
                }
            }
            return resultStr;
        }

        public static bool IsNotEmpty(this string input)
        {
            return !String.IsNullOrEmpty(input);
        }

        public static string StripAccents(this string input)
        {
            var text = input.SafeNormalize(NormalizationForm.FormD);
            var chars =
                text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray();
            return new string(chars).SafeNormalize(NormalizationForm.FormC);
        }

        public static string ToPascalCase(this string baseStr)
        {
            baseStr = baseStr?.Trim();
            if (String.IsNullOrEmpty(baseStr))
                return String.Empty;

            if (!baseStr.Contains(" ")) return baseStr;

            baseStr = CultureInfo.GetCultureInfo("en-US").TextInfo.ToTitleCase(baseStr);
            return String.Join(String.Empty, baseStr.Split(new char[] { }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static string ToTitleCase(this string baseStr)
        {
            if (String.IsNullOrEmpty(baseStr))
                return String.Empty;

            const string pattern = @"(?<=\w)(?=[A-Z])";
            baseStr = Regex.Replace(baseStr.ToPascalCase(), pattern, " ", RegexOptions.None);
            return baseStr.Substring(0, 1).ToUpperInvariant() + baseStr.Substring(1);
        }

        public static string SafeNormalize(this string input, NormalizationForm normalizationForm = NormalizationForm.FormC)
        {
            try
            {
                return StringTools.ReplaceNonCharacters(input, '?').Normalize(normalizationForm);
            }
            catch (ArgumentException e)
            {
                throw new InvalidDataException("String contains invalid characters. Data: " + Convert.ToHexString(Encoding.UTF32.GetBytes(input)), e);
            }
        }
    }
}
