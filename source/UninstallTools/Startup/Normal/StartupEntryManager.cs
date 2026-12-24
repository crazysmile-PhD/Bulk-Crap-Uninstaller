/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Startup.Normal;

public static class StartupEntryManager
{
    internal static bool Matches(StartupEntry entry)
    {
        if (!entry.IsRegKey)
        {
            var path = ShortcutPath(entry.Point, entry.EntryLongName);
            return entry.Shortcut is { } snapshot && !FileSystemGuard.HasLink(path) &&
                   FileSystemGuard.ReadIdentity(path, false) == snapshot;
        }

        using var key = RegistryTools.OpenRegistryKey(entry.Point.Path);
        return Matches(key, entry);
    }

    private static bool Matches(RegistryKey? key, StartupEntry entry) =>
        key?.GetValue(entry.EntryLongName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value &&
        string.Equals(value, entry.RawValue, StringComparison.Ordinal) && key.GetValueKind(entry.EntryLongName) == entry.ValueKind;

    private static string ShortcutPath(StartupPointData point, string name)
    {
        if (point.IsRegKey || !Path.IsPathFullyQualified(point.Path) ||
            !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(name), ".lnk", StringComparison.OrdinalIgnoreCase) ||
            name.Contains(':', StringComparison.Ordinal) || FileSystemGuard.HasLink(point.Path))
            throw new IOException("Cannot verify the startup shortcut location.");
        return Path.Combine(point.Path, name);
    }

    internal static void Delete(StartupEntry entry)
    {
        if (entry.IsRegKey)
        {
            using var key = RegistryTools.OpenRegistryKey(entry.Point.Path, true);
            if (key == null || !Matches(key, entry)) throw Changed(entry);
            key.DeleteValue(entry.EntryLongName);
        }
        else
        {
            var path = ShortcutPath(entry.Point, entry.EntryLongName);
            using var handle = FileSystemGuard.OpenReviewed(path, false, entry.Shortcut ?? throw Changed(entry), true);
            FileSystemGuard.DeleteReviewed(handle, path);
        }
    }

    internal static void SetDisabled(StartupEntry entry, bool disabled)
    {
        if (!Matches(entry)) throw Changed(entry);
        SetState(entry.Point, entry.EntryLongName, disabled);
    }

    private static void SetState(StartupPointData point, string name, bool disabled)
    {
        using var key = RegistryTools.CreateSubKeyRecursively(point.ApprovalPath);
        var state = new byte[12];
        state[0] = disabled ? (byte)3 : (byte)2;
        key.SetValue(name, state, RegistryValueKind.Binary);
    }

    public static void MoveToRegistry(StartupEntry startupEntry)
    {
        ArgumentNullException.ThrowIfNull(startupEntry);
        if (!startupEntry.IsRegKey)
            Move(startupEntry, StartupPointData.Registry(startupEntry.AllUsers));
    }

    internal static void SetAllUsers(StartupEntry entry, bool allUsers) =>
        Move(entry, StartupEntryFactory.RunLocations.First(point => point.IsRegKey == entry.IsRegKey &&
            point.IsRunOnce == entry.IsRunOnce && point.AllUsers == allUsers && !point.IsWow));

    // A failed operation must leave a usable source. Never overwrite an existing
    // value or shortcut. Delete the original only after verifying the destination.
    internal static void Move(StartupEntry entry, StartupPointData target)
    {
        if (string.IsNullOrWhiteSpace(entry.RawValue) || !Matches(entry)) throw Changed(entry);
        var name = entry.EntryLongName;
        FileSystemGuard.Identity? shortcut = null;
        if (target.IsRegKey)
        {
            using var run = RegistryTools.CreateSubKeyRecursively(target.Path);
            if (run.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) throw Conflict(name);
            PrepareState(target, entry);
            if (run.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) throw Conflict(name);
            run.SetValue(name, entry.RawValue, entry.ValueKind);
            if (!Matches(run, entry)) throw Changed(entry);
        }
        else
        {
            var from = ShortcutPath(entry.Point, name);
            var to = ShortcutPath(target, name);
            if (File.Exists(to) || Directory.Exists(to)) throw Conflict(name);
            PrepareState(target, entry);
            using (FileSystemGuard.OpenReviewed(from, false, entry.Shortcut ?? throw Changed(entry), false))
                File.Copy(from, to, overwrite: false);
            shortcut = FileSystemGuard.ReadIdentity(to, false);
            if (shortcut == null || shortcut.Value.Size != entry.Shortcut.Value.Size ||
                !string.Equals(WindowsTools.ResolveShortcutCommand(to), entry.RawValue, StringComparison.Ordinal))
                throw Changed(entry);
        }

        Delete(entry);
        entry.Moved(target, shortcut);
    }

    private static void PrepareState(StartupPointData target, StartupEntry entry)
    {
        using var approval = RegistryTools.OpenRegistryKey(target.ApprovalPath);
        if (approval?.GetValue(entry.EntryLongName) is byte[] { Length: > 0 } existing)
        {
            if (((existing[0] & 1) != 0) != entry.Disabled) throw Conflict(entry.EntryLongName);
        }
        else if (entry.Disabled) SetState(target, entry.EntryLongName, true);
    }

    private static IOException Changed(StartupEntry entry) =>
        new($"The startup item is missing or changed: {entry.EntryLongName}");
    private static IOException Conflict(string name) => new($"A startup item already exists at the destination: {name}");

    internal static void CreateBackup(StartupEntry entry, string backupPath)
    {
        if (!Matches(entry)) throw Changed(entry);
        var path = Path.Combine(backupPath, "Startup - " + PathTools.SanitizeFileName(entry.EntryLongName));
        if (!entry.IsRegKey)
        {
            File.Copy(ShortcutPath(entry.Point, entry.EntryLongName), path, overwrite: false);
            return;
        }

        static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        if (entry.EntryLongName.AsSpan().ContainsAny('\r', '\n') || entry.RawValue.AsSpan().ContainsAny('\r', '\n'))
            throw new IOException("Cannot export a multiline startup command.");
        var data = entry.ValueKind == RegistryValueKind.ExpandString
            ? "hex(2):" + string.Join(',', Encoding.Unicode.GetBytes(entry.RawValue + '\0')
                .Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)))
            : "\"" + Escape(entry.RawValue) + "\"";
        using var file = new FileStream(path + ".reg", FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var output = new StreamWriter(file, Encoding.Unicode);
        output.WriteLine("Windows Registry Editor Version 5.00");
        output.WriteLine();
        output.WriteLine($"[{entry.Point.Path}]");
        output.WriteLine($"\"{Escape(entry.EntryLongName)}\"={data}");
    }
}
