using System;
using System.Collections.Generic;
using System.IO;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

// Only directory metadata is shared between targets. Never reuse a removal identity,
// confidence score or application association from another target or scan.
internal sealed class DriveDirectorySnapshot(DirectoryInfo directory)
{
    internal DirectoryInfo Directory { get; } = directory;
    internal string Name => Directory.Name;
    internal List<DriveDirectorySnapshot> Children { get; } = [];
    internal bool KnownFolder { get; private init; }
    internal bool AllChildrenScanned { get; private set; }

    internal static IEnumerable<DriveDirectorySnapshot> Read(IEnumerable<string> roots,
        Action<Exception> reportError, Action<string> reportProgress)
    {
        var budget = ScanBudget.FileTree();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in roots)
        {
            if (budget.Exhausted) yield break;
            if (string.IsNullOrWhiteSpace(path)) continue;
            DriveDirectorySnapshot root;
            try
            {
                var directory = new DirectoryInfo(path);
                var fullPath = Path.TrimEndingDirectorySeparator(directory.FullName);
                if (!seen.Add(fullPath) || FileSystemGuard.HasLink(fullPath)) continue;
                if ((File.GetAttributes(fullPath) & FileAttributes.Directory) == 0)
                    throw new IOException($"Junk scan root is not a directory: {path}");
                root = new DriveDirectorySnapshot(directory);
            }
            catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException) { continue; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                reportError(ex);
                continue;
            }

            root.ReadChildren(0, budget, reportError, reportProgress);
            yield return root;
        }
    }

    private void ReadChildren(int depth, ScanBudget budget, Action<Exception> reportError, Action<string> reportProgress)
    {
        reportProgress(Directory.FullName);
        var count = 0;
        try
        {
            foreach (var child in FileSystemGuard.Directories(Directory.FullName, budget, includeLinks: true))
            {
                count++;
                var attributes = child.Attributes;
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    UninstallToolsGlobalConfig.IsSystemDirectory(child, attributes)) continue;

                Children.Add(new DriveDirectorySnapshot(child) { KnownFolder = UninstallToolsGlobalConfig.IsKnownFolder(child) });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reportError(new IOException($"Failed to scan directory {Directory.FullName}: {ex.Message}", ex));
            return;
        }

        // A skipped system directory or junction must prevent the empty/fully matched bonus.
        AllChildrenScanned = count == Children.Count;
        if (depth < 2)
            foreach (var child in Children)
            {
                if (budget.Exhausted) break;
                child.ReadChildren(depth + 1, budget, reportError, reportProgress);
            }
    }
}
