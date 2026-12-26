using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Security.Cryptography;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Junk.Finders.Drive;

internal static class FirefoxCache
{
    internal static string? Installation(ApplicationUninstallerEntry app)
    {
        if (!string.Equals(app.Publisher, "Mozilla", StringComparison.OrdinalIgnoreCase) ||
            !(app.DisplayName.StartsWith("Mozilla Firefox (", StringComparison.OrdinalIgnoreCase) ||
              app.DisplayName.StartsWith("Firefox Developer Edition (", StringComparison.OrdinalIgnoreCase) ||
              app.DisplayName.StartsWith("Mozilla Firefox Developer Edition (", StringComparison.OrdinalIgnoreCase)) ||
            app.UninstallerFullFilename is not { } helper || !WindowsCommands.IsDrivePath(helper) ||
            !helper.EndsWith(@"\uninstall\helper.exe", StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(Path.GetDirectoryName(helper)) is not { } root || !FolderRemoval.IsCandidate(root))
            return null;

        return app.ConfirmedInstallLocation == null || PathTools.PathsEqual(root, app.ConfirmedInstallLocation)
            ? root : null;
    }

    internal static IEnumerable<(string Path, string Config)> Find(string install, string local, string roaming,
        ScanBudget budget)
    {
        var profiles = Path.Combine(roaming, @"Mozilla\Firefox\Profiles");
        if (!Directory.Exists(profiles) || FileSystemGuard.HasLink(profiles)) yield break;
        foreach (var profile in FileSystemGuard.Directories(profiles, budget))
        {
            var config = Path.Combine(profile.FullName, "compatibility.ini");
            if (!Owned(config, install)) continue;
            foreach (var folder in new[] { @"cache2\entries", "startupCache" })
            {
                var entries = Path.Combine(local, @"Mozilla\Firefox\Profiles", profile.Name, folder);
                if (!Directory.Exists(entries) || FileSystemGuard.HasLink(entries) ||
                    !FolderRemoval.IsCandidate(entries) || !FileSystemGuard.IsCanonicalPath(entries)) continue;
                foreach (var path in FileSystemGuard.Files(entries, false, budget, static (ref FileSystemEntry entry) => entry.ToFullPath()))
                    if (IsEntry(path)) yield return (path, config);
            }
        }
    }

    // Never remove the profile or infer ownership from a profile name. A different Firefox
    // channel may use the same parent directories. Recheck the installed path before recycling.
    internal static bool Owned(string config, string install)
    {
        if (!File.Exists(config) || FileSystemGuard.HasLink(config) || !FileSystemGuard.IsCanonicalPath(config) ||
            new FileInfo(config).Length is 0 or > 16384) return false;
        var lines = File.ReadAllLines(config);
        return lines.Length > 0 && lines[0] == "[Compatibility]" &&
               Matches("LastPlatformDir=", install) && Matches("LastAppDir=", Path.Combine(install, "browser"));

        bool Matches(string prefix, string expected) =>
            lines.Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .SequenceEqual([prefix + expected], StringComparer.OrdinalIgnoreCase);
    }

    internal static bool IsEntry(string path)
    {
        if (FileSystemGuard.HasLink(path) || !FileSystemGuard.IsCanonicalPath(path) ||
            !RemovalLocations.Default.Allows(path, false)) return false;
        var name = Path.GetFileName(path);
        if (Path.GetFileName(Path.GetDirectoryName(path)) == "startupCache")
            return IsStartupCache(path, name);
        // Mozilla netwerk/cache2/CacheFileMetadata.cpp and CacheFileIOManager.cpp.
        // Validate the trailer, chunk table, metadata header and URL key against the filename.
        if (name.Length != 40 || !name.All(char.IsAsciiHexDigit)) return false;
        using var input = File.OpenRead(path);
        if (input.Length is < 48 or > int.MaxValue) return false;
        Span<byte> trailer = stackalloc byte[8];
        input.Position = input.Length - trailer.Length;
        input.ReadExactly(trailer);
        var offset = BinaryPrimitives.ReadInt32BigEndian(trailer[4..]);
        if (offset < 0 || offset >= input.Length - 40) return false;
        const int chunkSize = 256 * 1024;
        var chunks = (offset + (long)chunkSize - 1) / chunkSize;
        input.Position = offset + 4 + 2 * chunks;
        Span<byte> header = stackalloc byte[32];
        if (input.ReadAtLeast(header, header.Length, false) != header.Length) return false;
        var version = BinaryPrimitives.ReadUInt32BigEndian(header);
        var length = BinaryPrimitives.ReadInt32BigEndian(header[24..]);
        if (version is not (3 or 4) || (version == 4 && BinaryPrimitives.ReadUInt32BigEndian(trailer) != 4) ||
            BinaryPrimitives.ReadUInt32BigEndian(header[28..]) != 0 || length is < 9 or > 16384 ||
            input.Position + length + 1 > input.Length - (version == 4 ? 8 : 4)) return false;
        Span<byte> key = new byte[length];
        input.ReadExactly(key);
        if (input.ReadByte() != 0 || key.Contains((byte)0) ||
            (key.IndexOf(":https://"u8) < 0 && key.IndexOf(":http://"u8) < 0)) return false;
        // SHA-1 is the filename convention of this file format, not a security decision.
#pragma warning disable CA5350
        return name.Equals(Convert.ToHexString(SHA1.HashData(key)), StringComparison.OrdinalIgnoreCase);
#pragma warning restore CA5350
    }

    // Mozilla StartupCache, ScriptPreloader and URLPreloader use separate formats.
    private static bool IsStartupCache(string path, string name)
    {
        ReadOnlySpan<byte> signature = name switch
        {
            "startupCache.8.little" or "startupCache.4.little" => "startupcache0002\0"u8,
            "scriptCache.bin" or "scriptCache-current.bin" or "scriptCache-child.bin" or
                "scriptCache-child-current.bin" => "mozXDRcachev003\0"u8,
            "urlCache-current.bin" or "urlCache.bin" => "mozURLcachev003\0"u8,
            _ => default
        };
        if (signature.IsEmpty) return false;
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[24];
        if (stream.ReadAtLeast(header, header.Length, false) != header.Length || !header.StartsWith(signature))
            return false;
        var size = BinaryPrimitives.ReadUInt32LittleEndian(header[signature.Length..]);
        var prefixSize = signature.Length + (signature[0] == 's' ? 4 : 8);
        return size > 0 && size <= stream.Length - prefixSize;
    }
}
