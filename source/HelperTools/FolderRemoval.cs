using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Klocman;

// The same policy is used when generating a command, dispatching it and opening
// the standalone helper. The helper does not trust the caller's validation.
internal static class FolderRemoval
{
    internal const string Executable = "UniversalUninstaller.exe";
    internal const int PartialExitCode = 0x40002002;

    internal static bool IsCandidate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':' || path.AsSpan(2).Contains(':') ||
            path.AsSpan().ContainsAny('"', '\0', '/')) return false;
        try
        {
            path = Path.TrimEndingDirectorySeparator(path);
            if (Path.GetDirectoryName(path) == null || path[^1] is '.' or ' ' ||
                !string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return false;
            return !Protected.Roots.Contains(path) && !Protected.Trees.Any(root =>
                path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static class Protected
    {
        internal static readonly HashSet<string> Roots = new(StringComparer.OrdinalIgnoreCase);
        internal static readonly List<string> Trees = [];

        static Protected()
        {
            foreach (var value in Enum.GetValues<Environment.SpecialFolder>())
            {
                var folder = Environment.GetFolderPath(value, Environment.SpecialFolderOption.DoNotVerify);
                Add(folder, value is Environment.SpecialFolder.Windows or Environment.SpecialFolder.System or
                    Environment.SpecialFolder.SystemX86);
            }
            Add(AppContext.BaseDirectory, true);
            Add(Path.GetTempPath(), false);
            AddBelow(Environment.SpecialFolder.UserProfile, "Downloads", false);
            AddBelow(Environment.SpecialFolder.LocalApplicationData, "Programs", false);
            AddBelow(Environment.SpecialFolder.ProgramFiles, "WindowsApps", true);
            AddBelow(Environment.SpecialFolder.ProgramFilesX86, "WindowsApps", true);
        }

        private static void AddBelow(Environment.SpecialFolder folder, string subfolder, bool subtree)
        {
            var parent = Environment.GetFolderPath(folder);
            if (parent.Length != 0) Add(Path.Combine(parent, subfolder), subtree);
        }

        private static void Add(string folder, bool subtree)
        {
            if (!Path.IsPathFullyQualified(folder)) return;
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (subtree) Trees.Add(path + Path.DirectorySeparatorChar);
            for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
                if (!Roots.Add(current)) break;
        }
    }

    internal static RemovalPlan Review(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCandidate(path)) throw new IOException($"Not an application directory: {path}");
        var root = new DirectoryInfo(Path.TrimEndingDirectorySeparator(path));
        if (FileSystemGuard.HasLink(root.FullName) || !FileSystemGuard.IsCanonicalDirectory(root.FullName))
            throw new IOException($"Cannot verify the application directory: {path}");
        return new RemovalPlan(root, cancellationToken);
    }
}

// Capture the complete tree once. The UI creates controls only for expanded nodes
// and uses these same entries to calculate folder totals and the deletion plan.
internal sealed class RemovalPlan
{
    private readonly List<RemovalItem> _items = [];

    internal RemovalPlan(DirectoryInfo root, CancellationToken cancellationToken)
    {
        Root = new RemovalItem(root, null);
        _items.Add(Root);
        for (var i = 0; i < _items.Count; i++)
        {
            var parent = _items[i];
            if (parent.Info is not DirectoryInfo directory) continue;
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = new RemovalItem(entry, parent);
                parent.Children.Add(item);
                _items.Add(item);
            }
        }
        for (var i = _items.Count - 1; i > 0; i--)
        {
            var child = _items[i];
            var parent = child.Parent!;
            parent.Bytes = checked(parent.Bytes + child.Bytes);
        }
    }

    internal RemovalItem Root { get; }
    internal bool HasSelection => _items.Exists(static item => item.Selected);

    internal int DeleteSelected(CancellationToken cancellationToken = default)
    {
        if (!HasSelection) return 1;
        // Validate the entire selection before deleting even one file. Also verify
        // directories containing a selected child when their own check box is off.
        if (FileSystemGuard.HasLink(Root.Info.FullName) || !FileSystemGuard.IsCanonicalDirectory(Root.Info.FullName))
            throw new IOException("The reviewed directory changed.");
        var directories = new Dictionary<RemovalItem, SafeFileHandle>();
        try
        {
            // Open parents before children and deny renames until the operation finishes.
            // Directory timestamps legitimately change as their children are removed.
            foreach (var item in _items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Info is DirectoryInfo)
                    directories.Add(item, FileSystemGuard.OpenReviewed(item.Info.FullName, true, item.Identity, item.Selected));
                else if (item.Selected && FileSystemGuard.ReadIdentity(item.Info.FullName, false) != item.Identity)
                    throw new IOException($"The reviewed item changed: {item.Info.FullName}");
            }

            for (var i = _items.Count - 1; i >= 0; i--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = _items[i];
                if (!item.Selected) continue;
                if (directories.Remove(item, out var directory))
                {
                    using (directory) FileSystemGuard.DeleteReviewed(directory, item.Info.FullName);
                }
                else
                {
                    using var file = FileSystemGuard.OpenReviewed(item.Info.FullName, false, item.Identity, true);
                    FileSystemGuard.DeleteReviewed(file, item.Info.FullName);
                }
            }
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
        Identity = FileSystemGuard.ReadIdentity(info.FullName, info is DirectoryInfo) ??
            throw new IOException($"A link or changed item cannot be reviewed: {info.FullName}");
        Bytes = info is FileInfo ? checked((long)Identity.Size) : 0;
    }

    internal FileSystemInfo Info { get; }
    internal FileSystemGuard.Identity Identity { get; }
    internal RemovalItem? Parent { get; }
    internal List<RemovalItem> Children { get; } = [];
    internal bool Selected { get; private set; } = true;
    internal long Bytes { get; set; }

    internal void Select(bool selected)
    {
        var pending = new Stack<RemovalItem>();
        pending.Push(this);
        while (pending.TryPop(out var item))
        {
            item.Selected = selected;
            foreach (var child in item.Children) pending.Push(child);
        }

        if (!selected)
            for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent) ancestor.Selected = false;
    }
}
