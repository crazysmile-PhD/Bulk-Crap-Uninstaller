using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Klocman;

// Windows Installer registers directory names as values. A matching registration
// can veto a folder action, never authorize one. Look up only the proposed path,
// without listing the key, reading its value data or opening installation media.
internal static class InstallerFolders
{
    private const string Machine = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\Folders";
    private const string User = @"SOFTWARE\Microsoft\Installer\Folders";

    internal static bool Contains(string directory) => Contains(directory, false);

    internal static bool Contains(string directory, bool includeParents)
    {
        using var system = Registry.LocalMachine.OpenSubKey(Machine);
        using var user = Registry.CurrentUser.OpenSubKey(User);
        using var local = Registry.CurrentUser.OpenSubKey(Machine);
        using var view = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var other = view.OpenSubKey(Machine);
        return Matches(directory, includeParents, name =>
            HasValue(system, name) || HasValue(user, name) || HasValue(local, name) || HasValue(other, name));
    }

    internal static bool Matches(string directory, bool includeParents, Func<string, bool> registered)
    {
        var current = Path.TrimEndingDirectorySeparator(directory);
        while (!string.IsNullOrEmpty(current))
        {
            if (registered(current + Path.DirectorySeparatorChar) || registered(current)) return true;
            if (!includeParents) return false;
            current = Path.GetDirectoryName(current);
            if (current == null || RemovalLocations.Default.IsRoot(current)) break;
        }
        return false;
    }

    private static bool HasValue(RegistryKey? key, string name)
    {
        if (key == null) return false;
        var status = RegQueryValueExW(key.Handle, name, 0, 0, 0, 0);
        return status switch
        {
            0 => true,
            2 => false,
            _ => throw new IOException("Cannot check Windows Installer folder registrations.", new Win32Exception(status))
        };
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegQueryValueExW(SafeRegistryHandle key, string name, nint reserved,
        nint type, nint data, nint length);
}
