/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Klocman.Tools;

namespace Klocman.Extensions
{
    public static class StringExtensions
    {










        public static string Reverse(this string value, int[] pattern)
        {
            if (value == null)
                throw new NullReferenceException();
            if (pattern == null)
                throw new ArgumentNullException(nameof(pattern));
            if (value.Length != pattern.Sum())
                throw new ArgumentException(
                    "Pattern doesn't match the string. Sum of the pattern's parts has to have length equal to the length the string.");

            var returnString = new StringBuilder();

            var index = 0;


            foreach (var length in pattern)
            {

                returnString.Append(value.Substring(index, length).Reverse().ToArray());


                index += length;
            }

            return returnString.ToString();
        }

        public static string ToHexString(this byte[] ba)
        {
            var hex = BitConverter.ToString(ba);
            return hex.Replace("-", "");
        }

        #region Methods




        public static string[] SplitNewlines(this string value, StringSplitOptions options)
        {
            return value.Split(new[] { "\r\n", "\n" }, options);
        }




        public static string Append(this string value, string append)
        {
            return String.Concat(value, append);
        }




        public static string Append(this string value, params string[] append)
        {
            return String.Concat(value, String.Concat(append));
        }








        public static string AppendIf(this string value, bool expression, params string[] append)
        {
            return expression ? String.Concat(value, String.Concat(append)) : value;
        }

        public static StringBuilder AppendIf(this StringBuilder value, bool expression, string append)
        {
            if (expression)
                value.Append(append);
            return value;
        }

        public static StringBuilder AppendIfFormat(this StringBuilder value, bool expression, string format,
            params object[] args)
        {
            if (expression)
                value.AppendFormat(format, args);
            return value;
        }






        public static bool Contains(this string value, string str, StringComparison comparisonType)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            return value.Contains(str, comparisonType);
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








        public static bool StartsWithAny(this string s, IEnumerable<string> items, StringComparison comparisonType)
        {
            return items.Any(item => s.StartsWith(item, comparisonType));
        }






        public static string DownconvertToAscii(this string input)
        {
            var tempContentsUnicode = Encoding.GetEncoding(1251).GetBytes(input);
            return Encoding.ASCII.GetString(tempContentsUnicode);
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




        public static string ExtendedTrim(this string s, IEnumerable<string> trimmers,
            StringComparison comparisonType)
        {
            if (String.IsNullOrEmpty(s))
                return String.Empty;

            var trimmerList = trimmers as IList<string> ?? trimmers.ToList();
            var resultStr = s.Trim();

            bool rerun;
            do
            {
                rerun = false;
                foreach (var trimmer in trimmerList)
                {
                    if (resultStr.EndsWith(trimmer, comparisonType))
                    {
                        var cutNum = resultStr.Length - trimmer.Length;

                        if (cutNum <= 0)
                            return String.Empty;

                        resultStr = resultStr.Substring(0, cutNum).Trim();
                        rerun = true;
                    }

                    if (resultStr.StartsWith(trimmer, comparisonType))
                    {
                        var cutNum = resultStr.Length - trimmer.Length;

                        if (cutNum <= 0)
                            return String.Empty;

                        resultStr = resultStr.Substring(trimmer.Length).Trim();
                        rerun = true;
                    }

                    if (rerun)
                        break;
                }
            }
            while (rerun);

            return resultStr;
        }








        public static int IndexOfAny(this string str, IEnumerable<char> chars, int startIndex)
        {
            var result = -1;
            foreach (var c in chars)
            {
                var i = str.IndexOf(c, startIndex);
                if (i >= 0 && (i < result || result < 0))
                    result = i;
            }
            return result;
        }






        public static bool IsNotEmpty(this string input)
        {
            return !String.IsNullOrEmpty(input);
        }

        public static string RemoveInvalidPathChars(this string value)
        {
            if (value == null)
                return String.Empty;
            return StringTools.InvalidPathChars.Aggregate(value,
                (current, str) => current.Replace(str.ToString(), String.Empty));
        }




        public static string RemoveNewLines(this string value)
        {
            if (value == null)
                return String.Empty;

            return StringTools.NewLineChars.Aggregate(value, (current, str) => current.Replace(str, String.Empty));
        }





        public static string RemoveSpecialCharacters(this string value)
        {
            if (value == null)
                return String.Empty;
            return Regex.Replace(value, @"[^\w ]", String.Empty);
        }





        public static string StripAccents(this string input)
        {
            var text = input.SafeNormalize(NormalizationForm.FormD);
            var chars =
                text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray();
            return new string(chars).SafeNormalize(NormalizationForm.FormC);
        }




        public static string ToCamelCase(this string baseStr)
        {
            if (String.IsNullOrEmpty(baseStr))
                return String.Empty;

            baseStr = baseStr.ToPascalCase();
            return baseStr.Substring(0, 1).ToLowerInvariant() + baseStr.Substring(1);
        }




        public static string ToNormalCase(this string baseStr)
        {
            if (String.IsNullOrEmpty(baseStr))
                return String.Empty;

            baseStr = baseStr.ToTitleCase().ToLowerInvariant();

            return baseStr.Substring(0, 1).ToUpperInvariant() + baseStr.Substring(1);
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




        public static StringFormat ToStringFormat(this ContentAlignment a)
        {
            var cFormat = new StringFormat();
            var lNum = (int)Math.Log((double)a, 2);
            cFormat.LineAlignment = (StringAlignment)(lNum / 4);
            cFormat.Alignment = (StringAlignment)(lNum % 4);
            cFormat.Trimming = StringTrimming.None;
            return cFormat;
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
                throw new InvalidDataException("String contains invalid characters. Data: " + Encoding.UTF32.GetBytes(input).ToHexString(), e);
            }
        }

        #endregion Methods
    }
}