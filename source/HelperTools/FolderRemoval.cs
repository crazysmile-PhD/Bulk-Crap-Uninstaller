using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Klocman;

internal static class FolderRemoval
{
    internal const string Executable = "UniversalUninstaller.exe";
    internal const int PartialExitCode = 0x40002002;

    internal static bool IsCandidate([NotNullWhen(true)] string? path) => RemovalLocations.Default.Allows(path, directory: true);

    internal static string? FindHelper(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) return null;
        var helper = Path.Combine(directory, Executable);
        return File.Exists(helper) && !FileSystemGuard.HasLink(helper) ? helper : null;
    }

    internal static RemovalPlan Review(string path, CancellationToken cancellationToken = default) =>
        Review(path, ScanBudget.FileTree(), cancellationToken: cancellationToken);

    internal static RemovalPlan Review(string path, ScanBudget budget, bool forCleanup = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCandidate(path)) throw new IOException($"Not an application directory: {path}");
        var root = new DirectoryInfo(Path.TrimEndingDirectorySeparator(path));
        if (FileSystemGuard.HasLink(root.FullName) || !FileSystemGuard.IsCanonicalPath(root.FullName))
            throw new IOException($"Cannot verify the application directory: {path}");
        return new RemovalPlan(root, budget, forCleanup, cancellationToken);
    }
}

internal sealed class RemovalPlan
{
    private readonly List<RemovalItem> _items = [];

    internal RemovalPlan(DirectoryInfo root, ScanBudget budget, bool forCleanup, CancellationToken cancellationToken)
    {
        if (forCleanup && RecoveryData.IsProtectedPath(root.FullName))
            throw new IOException($"This folder may contain personal data: {root.FullName}");
        budget.EnterDirectory(0);
        budget.Count(2L * root.FullName.Length);
        Root = new RemovalItem(root, null);
        _items.Add(Root);
        for (var i = 0; i < _items.Count; i++)
        {
            var parent = _items[i];
            if (parent.Info is not DirectoryInfo directory) continue;
            cancellationToken.ThrowIfCancellationRequested();
            if (InstallerFolders.Contains(directory.FullName))
                throw new IOException($"Windows Installer manages this folder: {directory.FullName}");
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();
                budget.Count(2L * entry.FullName.Length);
                if (forCleanup && RecoveryData.IsProtectedEntry(entry))
                    throw new IOException($"This folder may contain personal data: {directory.FullName}");
                if (entry is DirectoryInfo) budget.EnterDirectory(parent.Depth + 1);
                var item = new RemovalItem(entry, parent);
                parent.Children.Add(item);
                _items.Add(item);
            }
        }
        for (var i = _items.Count - 1; i > 0; i--)
        {
            var child = _items[i];
            var parent = child.Parent!;
            parent.IncludeChildTotals(child);
        }
    }

    internal RemovalItem Root { get; }
    internal IReadOnlyList<RemovalItem> Entries => _items;
    internal bool HasSelection => Root.SelectedCount != 0;

    internal void ValidateContents()
    {
        foreach (var item in _items)
        {
            if ((item.Info is DirectoryInfo && InstallerFolders.Contains(item.Info.FullName)) ||
                FileSystemGuard.ReadIdentity(item.Info.FullName, item.Info is DirectoryInfo) != item.Identity)
                throw new IOException($"The reviewed item changed: {item.Info.FullName}");
            if (item.Info is not DirectoryInfo directory) continue;
            var remaining = item.Children.Select(child => child.Info.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var entry in directory.EnumerateFileSystemInfos())
                if (!remaining.Remove(entry.Name) || (entry.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    RecoveryData.IsProtectedEntry(entry))
                    throw new IOException($"The reviewed directory changed: {directory.FullName}");
            if (remaining.Count != 0)
                throw new IOException($"The reviewed directory changed: {directory.FullName}");
        }
    }

    internal int RemovedCount { get; private set; }

    internal int DeleteSelected(CancellationToken cancellationToken = default) => DeleteSelected(null, cancellationToken);

    internal int DeleteSelected(Action<int, int>? reportProgress, CancellationToken cancellationToken)
    {
        RemovedCount = 0;
        if (!HasSelection) return 1;
        if (!new RemovalLocations().Allows(Root.Info.FullName, directory: true) ||
            FileSystemGuard.HasLink(Root.Info.FullName) || !FileSystemGuard.IsCanonicalPath(Root.Info.FullName))
            throw new IOException("The reviewed directory changed.");
        var directories = new Dictionary<RemovalItem, SafeFileHandle>();
        try
        {
            foreach (var item in _items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Info is DirectoryInfo)
                {
                    if (InstallerFolders.Contains(item.Info.FullName))
                        throw new IOException($"Windows Installer manages this folder: {item.Info.FullName}");
                    directories.Add(item, FileSystemGuard.OpenReviewed(item.Info.FullName, true, item.Identity, item.Selected));
                }
                else if (item.Selected && FileSystemGuard.ReadIdentity(item.Info.FullName, false) != item.Identity)
                    throw new IOException($"The reviewed item changed: {item.Info.FullName}");
            }

            for (var i = _items.Count - 1; i >= 0; i--)
            {
                var item = _items[i];
                if (!item.Selected) continue;
                reportProgress?.Invoke(RemovedCount, Root.SelectedCount);
                cancellationToken.ThrowIfCancellationRequested();
                if (directories.Remove(item, out var directory))
                {
                    using (directory) FileSystemGuard.DeleteReviewed(directory, item.Info.FullName);
                }
                else
                {
                    using var file = FileSystemGuard.OpenReviewed(item.Info.FullName, false, item.Identity, true);
                    FileSystemGuard.DeleteReviewed(file, item.Info.FullName);
                }
                RemovedCount++;
            }
        }
        catch (OperationCanceledException) when (RemovedCount > 0 && cancellationToken.IsCancellationRequested)
        {
            // Deletions already committed cannot be represented by the "skipped" exit code.
            return FolderRemoval.PartialExitCode;
        }
        finally
        {
            foreach (var handle in directories.Values) handle.Dispose();
        }
        return Root.Selected && !Directory.Exists(Root.Info.FullName) ? 0 : FolderRemoval.PartialExitCode;
    }
}

internal sealed class RemovalItem
{
    internal RemovalItem(FileSystemInfo info, RemovalItem? parent)
    {
        Info = info;
        Parent = parent;
        Depth = parent == null ? 0 : parent.Depth + 1;
        Identity = FileSystemGuard.ReadIdentity(info.FullName, info is DirectoryInfo) ??
            throw new IOException($"A link or changed item cannot be reviewed: {info.FullName}");
        SelectedBytes = Bytes = info is FileInfo ? checked((long)Identity.Size) : 0;
    }

    internal int Depth { get; }
    internal FileSystemInfo Info { get; }
    internal FileSystemGuard.Identity Identity { get; }
    internal RemovalItem? Parent { get; }
    internal List<RemovalItem> Children { get; } = [];
    internal bool Selected { get; private set; } = true;
    internal long Bytes { get; private set; }
    internal long SelectedBytes { get; private set; }
    internal int Count { get; private set; } = 1;
    internal int SelectedCount { get; private set; } = 1;

    internal void IncludeChildTotals(RemovalItem child)
    {
        SelectedBytes = Bytes = checked(Bytes + child.Bytes);
        SelectedCount = Count = checked(Count + child.Count);
    }

    internal void Select(bool selected)
    {
        var countDelta = (selected ? Count : 0) - SelectedCount;
        if (countDelta == 0) return;
        var byteDelta = (selected ? Bytes : 0) - SelectedBytes;
        if (Children.Count == 0) SelectSubtree(selected);
        else
        {
            var pending = new Stack<RemovalItem>();
            pending.Push(this);
            while (pending.TryPop(out var item))
            {
                item.SelectSubtree(selected);
                foreach (var child in item.Children) pending.Push(child);
            }
        }

        for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (!selected && ancestor.Selected)
            {
                ancestor.Selected = false;
                countDelta--;
            }
            ancestor.SelectedCount += countDelta;
            ancestor.SelectedBytes += byteDelta;
        }
    }

    private void SelectSubtree(bool selected)
    {
        Selected = selected;
        SelectedCount = selected ? Count : 0;
        SelectedBytes = selected ? Bytes : 0;
    }
}
