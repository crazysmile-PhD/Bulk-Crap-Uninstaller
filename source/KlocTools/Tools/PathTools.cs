/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Buffers;
using System.IO;
using System.Collections.Generic;
using System.Text;

namespace Klocman.Tools;

internal static class PathTools
{
    private static readonly SearchValues<char> InvalidFileName = SearchValues.Create(Path.GetInvalidFileNameChars());
    private static readonly SearchValues<char> InvalidPath = SearchValues.Create(Path.GetInvalidPathChars());

    internal static bool HasInvalidPathCharacters(string path) => path.AsSpan().ContainsAny(InvalidPath);

    // Windows preserves combining characters in filenames. Unicode normalization,
    // culture-sensitive comparison and trimming leading slashes can conflate files.
    public static bool PathsEqual(string? left, string? right) =>
        !string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(right) &&
        Trim(left).Equals(Trim(right), StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<char> Trim(string value) =>
        Path.TrimEndingDirectorySeparator(value.AsSpan().Trim().Trim('"'));

    public static string NormalizePath(string path) => Trim(path).ToString();

    public static bool PathsEqual(FileSystemInfo? left, FileSystemInfo? right) =>
        PathsEqual(left?.FullName, right?.FullName);

    public static string SanitizeFileName(string name)
    {
        var clean = name.AsSpan().TrimEnd(". ");
        if (clean.IsEmpty) return "_";
        if (!clean.ContainsAny(InvalidFileName)) return clean.Length == name.Length ? name : clean.ToString();

        var output = new StringBuilder(clean.Length);
        var invalid = false;
        foreach (var ch in clean)
        {
            var replace = InvalidFileName.Contains(ch);
            if (!replace || !invalid) output.Append(replace ? '_' : ch);
            invalid = replace;
        }
        return output.ToString();
    }

    // Resolve absolute paths once at scan time. The shared index uses '/' as
    // its component boundary and keeps the double slash of a network share.
    public static string? NormalizeFilesystemPathForComparison(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) || path.AsSpan().ContainsAny(InvalidPath)) return null;
        try
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/').Replace('\\', '/');
        }
        catch (Exception ex) when (ExternalFailure.Path(ex)) { return null; }
    }

    // Probe whole components of a normalized path. Never treat a prefix such as
    // "Editor" as the owner of its sibling "Editor Plus".
    internal static bool MatchesAnyAncestor(HashSet<string> paths, string? filename)
    {
        if (paths.Count == 0) return false;
        var path = NormalizeFilesystemPathForComparison(filename).AsSpan();
        var lookup = paths.GetAlternateLookup<ReadOnlySpan<char>>();
        while (!path.IsEmpty)
        {
            if (lookup.Contains(path)) return true;
            var separator = path.LastIndexOf('/');
            if (separator < 0) break;
            path = path[..separator];
        }
        return false;
    }

    public static bool IsFilesystemPathInsideBasePath(string? basePath, string? subPath, bool includeExactMatch) =>
        ContainsNormalizedPath(NormalizeFilesystemPathForComparison(basePath),
            NormalizeFilesystemPathForComparison(subPath), includeExactMatch);

    public static bool ContainsNormalizedPath(string? parent, string? path, bool includeExactMatch) =>
        !string.IsNullOrEmpty(parent) && path != null && path.StartsWith(parent, StringComparison.OrdinalIgnoreCase) &&
        (path.Length == parent.Length ? includeExactMatch : path[parent.Length] == '/');
}
