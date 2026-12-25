/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;

namespace Klocman.Tools;

internal static class StringTools
{
    private static readonly string[] CompanySuffixes = ["corp", "corporation", "limited", "inc", "incorporated"];

    // Names are a hint for matching. Never reduce two different editions, product numbers
    // or publisher names to one simply because they share a prefix.
    internal static string StripStringFromVersionNumber(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var name = input.AsSpan().Trim();
        var end = name.Length;
        if (name[^1] == ')')
        {
            int opening = name.LastIndexOf('(');
            if (opening > 0)
            {
                var candidate = name[(opening + 1)..^1].Trim();
                if (IsVersion(candidate)) end = opening;
            }
        }
        else
        {
            var split = name.LastIndexOf(' ');
            if (split > 0 && IsVersion(name[(split + 1)..])) end = split;
        }
        if (end < name.Length)
        {
            var prefix = name[..end].TrimEnd();
            if (prefix.EndsWith(" version", StringComparison.OrdinalIgnoreCase))
                prefix = prefix[..^8].TrimEnd();
            if (!prefix.IsEmpty) name = prefix;
        }
        return name.Length == input.Length ? input : name.ToString();
    }

    private static bool IsVersion(ReadOnlySpan<char> value)
    {
        var labeled = value.StartsWith("v", StringComparison.OrdinalIgnoreCase);
        if (labeled) value = value[1..];
        if (value.IsEmpty || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[^1])) return false;
        var separator = false;
        for (var i = 1; i < value.Length; i++)
        {
            if (char.IsAsciiDigit(value[i])) continue;
            if (value[i] != '.' || !char.IsAsciiDigit(value[i - 1])) return false;
            separator = true;
        }
        return labeled || separator;
    }

    internal static string PublisherName(string? publisher)
    {
        if (string.IsNullOrWhiteSpace(publisher)) return string.Empty;
        var original = publisher.Replace("(R)", string.Empty, StringComparison.Ordinal);
        var name = original.AsSpan().Trim().Trim(",. ");
        while (!name.IsEmpty)
        {
            var previous = name;
            foreach (var suffix in CompanySuffixes)
            {
                var boundary = name.Length - suffix.Length;
                if (boundary <= 0 || name[boundary - 1] is not (' ' or ',') ||
                    !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                name = name[..boundary].TrimEnd(",. ");
                break;
            }
            if (previous.Length == name.Length) break;
        }
        return name.Length == original.Length ? original : name.ToString();
    }
}
