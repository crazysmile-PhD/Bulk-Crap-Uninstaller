/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Klocman.Tools;

public static class RegistryTools
{
    // Registry separators are backslashes only. Forward slashes, dots and
    // trailing spaces are valid data and must not become path instructions.
    private static (RegistryKey Hive, string Alias, string Child) Split(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Contains('\0', StringComparison.Ordinal)) throw new ArgumentException("Invalid key.", nameof(path));
        var slash = path.IndexOf('\\', StringComparison.Ordinal);
        var name = slash < 0 ? path : path[..slash];
        var child = slash < 0 ? string.Empty : path[(slash + 1)..];
        return name.ToUpperInvariant() switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => (Registry.LocalMachine, "HKLM", child),
            "HKCU" or "HKEY_CURRENT_USER" => (Registry.CurrentUser, "HKCU", child),
            "HKCR" or "HKEY_CLASSES_ROOT" => (Registry.ClassesRoot, "HKCR", child),
            "HKU" or "HKUS" or "HKEY_USERS" => (Registry.Users, "HKU", child),
            "HKCC" or "HKEY_CURRENT_CONFIG" => (Registry.CurrentConfig, "HKCC", child),
            _ => throw new ArgumentException("Unknown registry hive.", nameof(path))
        };
    }

    public static string GetKeyRoot(string fullPath, bool shortStyle)
    {
        var path = Split(fullPath);
        return shortStyle ? path.Alias : path.Hive.Name;
    }

    public static string StripKeyRoot(string fullPath) => Split(fullPath).Child;

    public static RegistryKey? OpenRegistryKey(string fullPath, bool writable = false)
    {
        var (root, _, child) = Split(fullPath);
        if (writable && string.IsNullOrEmpty(child)) throw new IOException("Cannot modify a registry hive.");
        return root.OpenSubKey(child, writable);
    }

    public static RegistryKey CreateSubKeyRecursively(string fullPath)
    {
        var (root, _, child) = Split(fullPath);
        if (string.IsNullOrEmpty(child)) throw new IOException("Cannot create a registry hive.");
        return root.CreateSubKey(child) ?? throw new IOException($"Cannot create {fullPath}.");
    }

    public static void OpenRegKeyInRegedit(string registryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryPath);
        using var settings = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit");
        settings.SetValue("LastKey", registryPath, RegistryValueKind.String);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!Path.IsPathFullyQualified(windows)) throw new DirectoryNotFoundException();
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(windows, "regedit.exe"), "/m")
            { UseShellExecute = true });
    }
}
