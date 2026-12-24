using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Klocman;

// Main package identities have five fields. This validates the transport format only.
// The deployment API must still confirm the current user's installed identity.
internal static class StorePackage
{
    internal static bool IsFullName([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 127) return false;
        ReadOnlySpan<char> text = value;
        Span<Range> fields = stackalloc Range[6];
        if (text.Split(fields, '_') != 5) return false;
        var name = text[fields[0]];
        var version = text[fields[1]];
        var architecture = text[fields[2]];
        var resource = text[fields[3]];
        var publisher = text[fields[4]];
        if (name.Length is < 3 or > 50 || !IsIdentifier(name) ||
            !IsIdentifier(architecture) || architecture.IsEmpty || resource.Length > 30 ||
            !IsIdentifier(resource) || publisher.Length != 13) return false;
        foreach (var c in publisher)
            if (!char.IsAsciiLetterOrDigit(c)) return false;

        Span<Range> components = stackalloc Range[5];
        if (version.Split(components, '.') != 4) return false;
        foreach (var item in components[..4])
            if (!ushort.TryParse(version[item], NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        return !text.Contains('\0');
    }

    private static bool IsIdentifier(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-')) return false;
        return true;
    }
}
