/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.IO;
using Microsoft.Win32;

namespace Klocman.Extensions;

internal static class RegistryKeyExtensions
{
    internal static string GetKeyName(this RegistryKey key)
    {
        var path = key.Name;
        return path[(path.AsSpan().LastIndexOf('\\') + 1)..];
    }

    internal static string? GetStringSafe(this RegistryKey key, string? name)
    {
        // Windows treats composed and decomposed filenames as distinct. Do not normalize
        // a command, and do not silently accept the prefix of a malformed string.
        if (key.GetValue(name) is not string value) return null;
        var end = value.AsSpan().IndexOf('\0');
        if (end < 0) return value;
        if (value.AsSpan(end).ContainsAnyExcept('\0'))
            throw new InvalidDataException($"Embedded NUL in registry value '{name}'.");
        return value[..end];
    }
}
