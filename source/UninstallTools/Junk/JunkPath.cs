using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UninstallTools.Junk;

internal static class JunkPath
{
    // Check ancestors first. A normal-looking child below a junction can be on a different volume.
    internal static bool HasLink(string path) => HasLink(path, File.GetAttributes);

    internal static bool HasLink(string path, Func<string, FileAttributes> getAttributes)
    {
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent) && HasLink(parent, getAttributes)) return true;
        try { return (getAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static EnumerationOptions ScanOptions(SearchOption search) => new()
    {
        RecurseSubdirectories = search == SearchOption.AllDirectories,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false
    };

    // A recursive deletion covers even entries the scan deliberately did not follow.
    internal static bool ContainsLink(DirectoryInfo root)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) return true;
                if (item is DirectoryInfo child) pending.Push(child);
            }
        }
        return false;
    }

    internal readonly record struct Identity(uint Volume, ulong FileId, long Created, long Modified, ulong Size);

    // Timestamps alone cannot distinguish a replaced directory from the one the user reviewed.
    internal static Identity? ReadIdentity(string path, bool directory)
    {
        const uint openExisting = 3, backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
        using var handle = CreateFileW(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero,
            openExisting, backupSemantics | openReparsePoint, IntPtr.Zero);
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

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        internal FileAttributes Attributes;
        internal long Created, Accessed, Modified;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);
}
