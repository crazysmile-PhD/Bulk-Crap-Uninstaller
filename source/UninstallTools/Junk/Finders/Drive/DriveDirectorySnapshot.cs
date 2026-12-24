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
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in roots)
        {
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

            root.ReadChildren(0, reportError, reportProgress);
            yield return root;
        }
    }

    private void ReadChildren(int depth, Action<Exception> reportError, Action<string> reportProgress)
    {
        reportProgress(Directory.FullName);
        DirectoryInfo[] directories;
        try
        {
            directories = Directory.GetDirectories();
            foreach (var child in directories)
            {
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
        AllChildrenScanned = directories.Length == Children.Count;
        if (depth < 2)
            foreach (var child in Children)
                child.ReadChildren(depth + 1, reportError, reportProgress);
    }
}
