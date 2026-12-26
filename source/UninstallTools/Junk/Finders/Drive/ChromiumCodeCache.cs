using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Klocman;
using Microsoft.Win32.SafeHandles;

namespace UninstallTools.Junk.Finders.Drive;

internal static class ChromiumCodeCache
{
    private static readonly SearchValues<char> Hex = SearchValues.Create("0123456789abcdefABCDEF");
    private static readonly SearchValues<char> LowerHex = SearchValues.Create("0123456789abcdef");

    internal static IEnumerable<string> Find(string profile, ScanBudget budget) =>
        SafeFolder(profile) ? Scan(Path.Combine(profile, "Code Cache"), budget) : [];

    internal static IEnumerable<string> FindEditorCache(string chrome, ScanBudget budget)
    {
        var version = Path.GetDirectoryName(chrome);
        if (version == null || Path.GetFileName(chrome) != "chrome" ||
            Path.GetFileName(Path.GetDirectoryName(version)) != "CachedData" ||
            Path.GetFileName(version) is not { Length: 40 } hash ||
            hash.AsSpan().IndexOfAnyExcept(Hex) >= 0) return [];
        return Scan(chrome, budget);
    }

    private static bool SafeFolder(string path) =>
        Path.IsPathFullyQualified(path) && Directory.Exists(path) && !FileSystemGuard.HasLink(path) &&
        FileSystemGuard.IsCanonicalPath(path) && FolderRemoval.IsCandidate(path) && !RecoveryData.IsProtectedPath(path);

    // Leave the entire index, sparse entries, nested folders and unfamiliar formats alone.
    private static List<string> Scan(string root, ScanBudget budget)
    {
        List<string> files = [];
        if (budget.Exhausted || !SafeFolder(root)) return files;
        foreach (var language in new[] { "js", "wasm" })
        {
            var folder = Path.Combine(root, language);
            if (!SafeFolder(folder)) continue;
            budget.EnterDirectory(0);
            foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*",
                         FileSystemGuard.ScanOptions(SearchOption.TopDirectoryOnly)))
            {
                budget.Count(2L * path.Length);
                var name = Path.GetFileName(path);
                if (!IsRecordName(name) ||
                    !File.Exists(path) || FileSystemGuard.HasLink(path) || !FileSystemGuard.IsCanonicalPath(path) ||
                    !RemovalLocations.Default.Allows(path, directory: false)) continue;
                var hash = ulong.Parse(name.AsSpan(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (Committed(path, hash, name[17] == '0', budget)) files.Add(path);
            }
        }
        return files;
    }

    private static bool IsRecordName(string name) =>
        name.Length == 18 && name[16] == '_' && name[17] is '0' or '1' &&
        name.AsSpan(0, 16).IndexOfAnyExcept(LowerHex) < 0;

    // An unrecognized record can be a personal file given a cache-like name.
    // Do not offer to remove it indirectly by selecting its directory.
    internal static bool ContainsInvalidRecord(RemovalPlan plan, ScanBudget budget)
    {
        foreach (var entry in plan.Entries)
        {
            if (entry.Info is not FileInfo file || entry.Parent?.Info.Name is not ("js" or "wasm") ||
                entry.Parent.Parent?.Info.Name != "Code Cache") continue;
            var name = file.Name;
            if (!IsRecordName(name)) continue;
            var hash = ulong.Parse(name.AsSpan(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (FileSystemGuard.HasLink(file.FullName) || !Committed(file.FullName, hash, name[17] == '0', budget))
                return true;
        }
        return false;
    }

    // Chromium net/disk_cache/simple/{simple_entry_format.h,simple_backend_version.h,simple_util.cc}.
    // Only the key and fixed-length records are read. The potentially large payload is skipped.
    private static bool Committed(string path, ulong hash, bool paired, ScanBudget budget)
    {
        const int recordSize = 24;
        using var stream = File.OpenRead(path);
        if (!SingleLink(stream) || stream.Length < 2 * recordSize) return false;
        Span<byte> record = stackalloc byte[recordSize];
        stream.ReadExactly(record);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        if (BinaryPrimitives.ReadUInt64LittleEndian(record) != 0xfcfb6d1ba7725c30 ||
            BinaryPrimitives.ReadUInt32LittleEndian(record[8..]) != 5 || length is 0 or > 65536 ||
            stream.Length < length + 2 * recordSize) return false;

        budget.Count(length + 3 * recordSize + SHA256.HashSizeInBytes);
        var key = new byte[length];
        stream.ReadExactly(key);
        // SHA-1 is Chromium's file naming convention, not a security decision.
#pragma warning disable CA5350
        if (BinaryPrimitives.ReadUInt64LittleEndian(SHA1.HashData(key)) != hash) return false;
#pragma warning restore CA5350
        stream.Position = stream.Length - recordSize;
        stream.ReadExactly(record);
        if (!Footer(record)) return false;
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(record[8..]);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        if (!paired) return flags <= 1 && size == 0;
        if (flags > 3 || size > int.MaxValue) return false;
        var keySize = (flags & 2) == 0 ? 0 : SHA256.HashSizeInBytes;
        var offset = stream.Length - 2 * recordSize - size - keySize;
        if (offset < recordSize + length) return false;
        if (keySize > 0)
        {
            Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
            stream.Position = stream.Length - recordSize - keySize;
            stream.ReadExactly(digest);
            if (!digest.SequenceEqual(SHA256.HashData(key))) return false;
        }
        stream.Position = offset;
        stream.ReadExactly(record);
        return Footer(record) && BinaryPrimitives.ReadUInt32LittleEndian(record[8..]) <= 1;
    }

    private static bool Footer(ReadOnlySpan<byte> record) =>
        BinaryPrimitives.ReadUInt64LittleEndian(record) == 0xf4fa6f45970d41d8;

    internal static bool SingleLink(FileStream stream) =>
        GetFileInformationByHandleEx(stream.SafeFileHandle, 1, out var info, 24) && info.Links == 1;

    // FILE_STANDARD_INFO, including the hard link count of the open file.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct StandardInfo
    {
        [FieldOffset(16)] internal uint Links;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type,
        out StandardInfo info, uint size);
}
