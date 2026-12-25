using System;
using System.ComponentModel;
using System.IO;
using System.IO.Enumeration;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Klocman;

internal static class FileSystemGuard
{
    // Check ancestors first. A normal-looking child below a junction can be on a different volume.
    internal static bool HasLink(string path) => HasLink(path, File.GetAttributes);

    internal static bool HasLink(string path, Func<string, FileAttributes> getAttributes)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // A deeply nested user path can reach the Windows path limit. Never
        // recurse the stack or construct the whole ancestor chain up front.
        var end = Path.GetPathRoot(path.AsSpan()).Length;
        try
        {
            while (true)
            {
                if ((getAttributes(path[..end]) & FileAttributes.ReparsePoint) != 0) return true;
                if (end == path.Length) return false;
                while (end < path.Length && path[end] is '\\' or '/') end++;
                var next = path.AsSpan(end).IndexOfAny('\\', '/');
                end = next < 0 ? path.Length : end + next;
            }
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static EnumerationOptions ScanOptions(SearchOption search) => new()
    {
        RecurseSubdirectories = search == SearchOption.AllDirectories,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false
    };

    // Count nonmatching names before materializing metadata for the few we need.
    internal static FileSystemEnumerable<DirectoryInfo> Directories(string directory, ScanBudget budget, bool includeLinks = false)
    {
        var options = ScanOptions(SearchOption.TopDirectoryOnly);
        if (includeLinks) options.AttributesToSkip = 0;
        budget.EnterDirectory(0);
        return new FileSystemEnumerable<DirectoryInfo>(directory,
            static (ref FileSystemEntry entry) => (DirectoryInfo)entry.ToFileSystemInfo(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
            {
                budget.Count(entry.IsDirectory ? 2L * (entry.Directory.Length + 1 + entry.FileName.Length) : 0);
                return entry.IsDirectory;
            }
        };
    }

    // Count directories and nonmatching files too. Silently truncating recursion would
    // turn a partial measurement into an apparently complete size.
    internal static FileSystemEnumerable<T> Files<T>(string directory, bool recursive, ScanBudget budget,
        FileSystemEnumerable<T>.FindTransform transform, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        budget.EnterDirectory(0);
        return new FileSystemEnumerable<T>(directory, transform,
            ScanOptions(recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
            {
                token.ThrowIfCancellationRequested();
                budget.Count(2L * (entry.Directory.Length + 1 + entry.FileName.Length));
                return !entry.IsDirectory;
            },
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
            {
                var relative = entry.Directory[entry.RootDirectory.Length..];
                budget.EnterDirectory(relative.Count(Path.DirectorySeparatorChar) + 1);
                return true;
            }
        };
    }

    internal readonly record struct Identity(uint Volume, ulong FileId, long Created, long Modified, ulong Size);

    // Timestamps alone cannot distinguish a replaced directory from the one the user reviewed.
    internal static Identity? ReadIdentity(string path, bool directory)
    {
        using var handle = Open(path, 0);
        return ReadIdentity(handle, path, directory);
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share = FileShare.ReadWrite | FileShare.Delete)
    {
        const uint openExisting = 3, backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
        return CreateFileW(path, access, share, IntPtr.Zero,
            openExisting, backupSemantics | openReparsePoint, IntPtr.Zero);
    }

    private static Identity? ReadIdentity(SafeFileHandle handle, string path, bool directory)
    {
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info))
        {
            var error = Marshal.GetLastWin32Error();
            if (error is 2 or 3) return null; // Missing file or directory.
            throw new IOException($"Cannot verify cleanup path {path}.", new Win32Exception(error));
        }
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            directory != ((info.Attributes & FileAttributes.Directory) != 0)) return null;
        return new Identity(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow,
            info.Created, info.Modified, ((ulong)info.SizeHigh << 32) | info.SizeLow);
    }

    // Some game libraries use a volume GUID. Resolve that one directory
    // through its open handle without enumerating every volume on the PC.
    internal static string ResolveVolumePath(string path)
    {
        if (!path.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase)) return path;
        using var handle = Open(path, 0);
        if (handle.IsInvalid) return path;
        var buffer = new char[Math.Max(512, path.Length + 1)];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length < 7 || length >= buffer.Length || !buffer.AsSpan().StartsWith(@"\\?\", StringComparison.Ordinal) ||
            !char.IsAsciiLetter(buffer[4]) || buffer[5] != ':' || buffer[6] != '\\') return path;
        return new string(buffer, 4, (int)length - 4);
    }

    internal static bool IsCanonicalPath(string path)
    {
        using var handle = Open(path, 0);
        if (handle.IsInvalid) return false;
        return HasCanonicalName(handle, path);
    }

    private static bool HasCanonicalName(SafeFileHandle handle, string path)
    {
        const string prefix = @"\\?\";
        var buffer = new char[path.Length + prefix.Length + 1];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        return length == path.Length + prefix.Length && buffer.AsSpan().StartsWith(prefix, StringComparison.Ordinal) &&
               buffer.AsSpan(prefix.Length, path.Length).Equals(path, StringComparison.OrdinalIgnoreCase);
    }

    // Check and delete through the same handle. Never follow a replacement link
    // or switch back to a recursive path-based delete after review.
    internal static SafeFileHandle OpenReviewed(string path, bool directory, Identity expected, bool removing)
    {
        const uint delete = 0x00010000, readAttributes = 0x80;
        var handle = Open(path, removing ? delete | readAttributes : readAttributes, FileShare.ReadWrite);
        try
        {
            if (ReadIdentity(handle, path, directory) != expected || !HasCanonicalName(handle, path))
                throw new IOException($"The reviewed path changed: {path}");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal static void DeleteReviewed(SafeFileHandle handle, string path)
    {
        // Ignore the read-only attribute for this link only, without changing other
        // hard links. Older file systems may support only FileDispositionInfo.
        const uint dispositionEx = 21, disposition = 4;
        uint flags = 0x01 | 0x10;
        if (SetFileInformationByHandle(handle, dispositionEx, ref flags, sizeof(uint))) return;
        var error = Marshal.GetLastWin32Error();
        if (error is 1 or 50 or 87)
        {
            uint remove = 1;
            if (SetFileInformationByHandle(handle, disposition, ref remove, sizeof(uint))) return;
            error = Marshal.GetLastWin32Error();
        }
        throw new IOException($"Cannot remove the reviewed path: {path}", new Win32Exception(error));
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] path, uint length, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, uint type, ref uint data, uint size);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        internal FileAttributes Attributes;
        internal long Created, Accessed, Modified;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);
}
