#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Properties;

namespace UninstallTools.Startup.Normal;

public static class StartupEntryManager
{
    private static readonly Lock EditLock = new();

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

    internal static byte[] SetDisabled(StartupEntry entry, bool disabled)
    {
        lock (EditLock)
        {
            if (!Matches(entry)) throw Changed(entry);
            // A removed approval must not be recreated. Compare on the same handle we write to.
            using var key = entry.Approval == null
                ? RegistryTools.CreateSubKeyRecursively(entry.Point.ApprovalPath)
                : RegistryTools.OpenRegistryKey(entry.Point.ApprovalPath, writable: true) ?? throw Changed(entry);
            VerifyApproval(entry, key);
            return WriteState(key, entry.EntryLongName, disabled);
        }
    }

    private static byte[] WriteState(RegistryKey key, string name, bool disabled)
    {
        var state = new byte[12];
        state[0] = disabled ? (byte)3 : (byte)2;
        key.SetValue(name, state, RegistryValueKind.Binary);
        return state;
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

    internal static void Move(StartupEntry entry, StartupPointData target) => Move(entry, target, Delete);

    internal static void Move(StartupEntry entry, StartupPointData target, Action<StartupEntry> removeSource)
    {
        lock (EditLock)
        {
            if (string.IsNullOrWhiteSpace(entry.RawValue) || !Matches(entry)) throw Changed(entry);
            if (!entry.IsRegKey && target.IsRegKey)
            {
                var path = ShortcutPath(entry.Point, entry.EntryLongName);
                using var reviewed = FileSystemGuard.OpenReviewed(path, false, entry.Shortcut ?? throw Changed(entry), false);
                var shortcut = WindowsTools.ReadStartupShortcut(path);
                if (!string.Equals(shortcut.Command, entry.RawValue, StringComparison.Ordinal) || !Matches(entry))
                    throw Changed(entry);
                if (shortcut.WorkingDirectory.Length != 0)
                    throw new IOException(string.Format(CultureInfo.CurrentCulture,
                        CompositeFormat.Parse(Localisation.Startup_WorkingDirectory), entry.EntryLongName, shortcut.WorkingDirectory));
            }
            VerifySourceApproval(entry);
            var move = new PendingMove(entry, target);
            try
            {
                move.CreateAndVerify();
                VerifySourceApproval(entry);
                removeSource(entry);
            }
            catch (Exception failure)
            {
                try { move.RollBack(); }
                catch (Exception rollback)
                {
                    var message = string.Format(CultureInfo.CurrentCulture,
                        CompositeFormat.Parse(Localisation.Startup_MoveRollbackFailed),
                        entry.EntryLongName, entry.Point.Path, target.Path);
                    throw new IOException(message, new AggregateException(failure, rollback));
                }
                throw;
            }
            // The original has already been removed. Failure to retire its state must
            // never roll back the surviving copy.
            try { RetireSourceApproval(entry, target); }
            finally { entry.Moved(target, move.Shortcut, move.Approval); }
        }
    }

    private static bool SameApproval(RegistryKey key, string name, byte[] reviewed) =>
        reviewed.Length != 0 && key.GetValue(name) is byte[] current &&
        key.GetValueKind(name) == RegistryValueKind.Binary && current.AsSpan().SequenceEqual(reviewed);

    private static void VerifySourceApproval(StartupEntry source)
    {
        using var key = RegistryTools.OpenRegistryKey(source.Point.ApprovalPath);
        VerifyApproval(source, key);
    }

    private static void VerifyApproval(StartupEntry source, RegistryKey? key)
    {
        var name = source.EntryLongName;
        if (HasValue(key, name)
            ? source.Approval == null || !SameApproval(key!, name, source.Approval)
            : source.Approval != null) throw Changed(source);
    }

    private static void RetireSourceApproval(StartupEntry source, StartupPointData target)
    {
        if (source.Approval == null ||
            string.Equals(source.Point.ApprovalPath, target.ApprovalPath, StringComparison.OrdinalIgnoreCase)) return;
        var name = source.EntryLongName;
        using var approval = RegistryTools.OpenRegistryKey(source.Point.ApprovalPath, writable: true);
        if (!HasValue(approval, name)) return;
        if (source.IsRegKey)
        {
            using var run = RegistryTools.OpenRegistryKey(source.Point.Path);
            if (HasValue(run, name)) return; // Another item now owns the name.
        }
        else
        {
            var path = ShortcutPath(source.Point, name);
            try { File.GetAttributes(path); return; }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        if (!SameApproval(approval!, name, source.Approval)) throw Changed(source);
        approval!.DeleteValue(name, throwOnMissingValue: false);
    }

    private static bool HasValue(RegistryKey? key, string name) =>
        key != null && key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);

    // Only the values and file created by this move may be undone. A failed move
    // never changes the source model, even if another writer prevents rollback.
    private sealed class PendingMove(StartupEntry source, StartupPointData target)
    {
        private readonly string _name = source.EntryLongName;
        private byte[]? _newApproval;
        private bool _created;
        internal FileSystemGuard.Identity? Shortcut { get; private set; }
        internal byte[]? Approval { get; private set; }

        internal void CreateAndVerify()
        {
            if (target.IsRegKey)
            {
                using var run = RegistryTools.CreateSubKeyRecursively(target.Path);
                if (HasValue(run, _name)) throw Conflict(_name);
                PrepareState();
                if (HasValue(run, _name)) throw Conflict(_name);
                run.SetValue(_name, source.RawValue, source.ValueKind);
                _created = true;
                if (!Matches(run, source)) throw Changed(source);
            }
            else
            {
                var from = ShortcutPath(source.Point, _name);
                var to = ShortcutPath(target, _name);
                if (File.Exists(to) || Directory.Exists(to)) throw Conflict(_name);
                PrepareState();
                var expected = source.Shortcut ?? throw Changed(source);
                using (FileSystemGuard.OpenReviewed(from, false, expected, false))
                    CopyShortcut(from, to);
                if (Shortcut?.Size != expected.Size ||
                    !string.Equals(WindowsTools.ResolveShortcutCommand(to), source.RawValue, StringComparison.Ordinal) ||
                    FileSystemGuard.ReadIdentity(to, false) != Shortcut) throw Changed(source);
            }

            using var approval = RegistryTools.OpenRegistryKey(target.ApprovalPath);
            if (HasValue(approval, _name))
            {
                Approval = approval!.GetValue(_name) as byte[];
                if (Approval is not { Length: > 0 } || ((Approval[0] & 1) != 0) != source.Disabled ||
                    approval.GetValueKind(_name) != RegistryValueKind.Binary) throw Changed(source);
            }
            else if (source.Disabled) throw Changed(source);
        }

        private void CopyShortcut(string from, string to)
        {
            // Capture identity before publishing the shortcut. A replacement at the
            // final path must never become the object we delete on failure.
            var temp = Path.Combine(Path.GetDirectoryName(to)!, Path.GetRandomFileName());
            File.Copy(from, temp, overwrite: false);
            var identity = FileSystemGuard.ReadIdentity(temp, false) ?? throw Conflict(to);
            try
            {
                using var staged = File.OpenHandle(temp, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                File.Move(temp, to, overwrite: false);
                _created = true;
                Shortcut = identity;
                // A quick retry may inherit the former destination's creation time.
                // Keep the staged file open until the volume, ID, size and last write
                // match. Future checks use the complete published identity.
                var published = FileSystemGuard.ReadIdentity(to, false) ?? throw Changed(source);
                if (identity with { Created = published.Created } != published) throw Changed(source);
                Shortcut = published;
            }
            catch when (!_created)
            {
                using var handle = FileSystemGuard.OpenReviewed(temp, false, identity, true);
                FileSystemGuard.DeleteReviewed(handle, temp);
                throw;
            }
        }

        private bool StateMatches(RegistryKey key) =>
            key.GetValue(_name) is byte[] { Length: > 0 } existing && key.GetValueKind(_name) == RegistryValueKind.Binary &&
            ((existing[0] & 1) != 0) == source.Disabled;

        private void PrepareState()
        {
            using var approval = RegistryTools.OpenRegistryKey(target.ApprovalPath);
            if (HasValue(approval, _name))
            {
                if (!StateMatches(approval!)) throw Conflict(_name);
            }
            else if (source.Disabled)
            {
                using var writable = RegistryTools.CreateSubKeyRecursively(target.ApprovalPath);
                if (HasValue(writable, _name)) throw Conflict(_name);
                _newApproval = WriteState(writable, _name, true);
            }
        }

        internal void RollBack()
        {
            if (!_created && _newApproval == null) return;
            // If the original disappeared independently, do not destroy the only
            // remaining copy. Report both locations for a fresh review.
            if (_created && !Matches(source)) throw Changed(source);
            if (target.IsRegKey)
            {
                using var run = RegistryTools.OpenRegistryKey(target.Path, writable: _created);
                if (HasValue(run, _name))
                {
                    if (!_created || !Matches(run, source)) throw Conflict(_name);
                    run!.DeleteValue(_name);
                }
            }
            else
            {
                var path = ShortcutPath(target, _name);
                if (FileSystemGuard.ReadIdentity(path, false) != null || File.Exists(path) || Directory.Exists(path))
                {
                    using var handle = FileSystemGuard.OpenReviewed(path, false, Shortcut ?? throw Conflict(_name), true);
                    FileSystemGuard.DeleteReviewed(handle, path);
                }
            }

            if (_newApproval == null) return;
            using var approval = RegistryTools.OpenRegistryKey(target.ApprovalPath, writable: true);
            if (!HasValue(approval, _name)) return;
            if (approval!.GetValue(_name) is not byte[] current || approval.GetValueKind(_name) != RegistryValueKind.Binary ||
                !current.AsSpan().SequenceEqual(_newApproval)) throw Conflict(_name);
            approval.DeleteValue(_name);
        }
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

        RegistryBackup.ExportValue(path + ".reg", entry.Point.Path, entry.EntryLongName);
    }
}
