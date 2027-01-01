#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk;

internal sealed class ProgramFilesOrphans(IEnumerable<string> customProgramFiles, Action<Exception>? reportError = null) : IJunkSource
{
    private PathOwnershipIndex _installed = new();
    private string[] _names = [];
    private string[] _publishers = [];
    private IReadOnlyList<DirectoryInfo> _roots = [];
    public string CategoryName => Localisation.Junk_ProgramFilesOrphans_GroupName;

    internal void Setup(ICollection<ApplicationUninstallerEntry> inventory)
    {
        _roots = UninstallToolsGlobalConfig.GetProgramFilesDirectories(customProgramFiles, reportError);
        _installed = new PathOwnershipIndex();
        foreach (var entry in inventory)
        {
            _installed.Add(PathTools.NormalizeFilesystemPathForComparison(entry.InstallLocation), entry);
            _installed.Add(PathTools.NormalizeFilesystemPathForComparison(entry.UninstallerLocation), entry);
        }

        _names = inventory.Select(entry => entry.DisplayNameTrimmed).Where(name => name.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _publishers = inventory.Select(entry => entry.PublisherTrimmed).Where(name => name.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal IEnumerable<IJunkResult> FindAllJunk(Action<DirectoryInfo>? beforeRead = null) => FindAllJunk(_roots, beforeRead);

    internal IEnumerable<IJunkResult> FindAllJunk(IEnumerable<DirectoryInfo> roots, Action<DirectoryInfo>? beforeRead = null,
        ScanBudget? budget = null)
    {
        budget ??= ScanBudget.FileTree();
        var results = new List<FileSystemJunk>();
        foreach (var root in roots)
        {
            try
            {
                if (FileSystemGuard.HasLink(root.FullName) || IsBlocked(root)) continue;
                beforeRead?.Invoke(root);
                foreach (var directory in root.EnumerateDirectories())
                {
                    budget.Count(2L * directory.FullName.Length);
                    InspectProduct(directory, results, beforeRead, budget);
                }
            }
            catch (Exception error) when (ExternalFailure.Path(error))
            {
                Report(root, error);
                if (budget.Exhausted) break;
            }
        }
        return results;
    }

    private static bool IsBlocked(DirectoryInfo directory) =>
        (File.GetAttributes(directory.FullName) & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0;

    private void InspectProduct(DirectoryInfo directory, List<FileSystemJunk> results, Action<DirectoryInfo>? beforeRead,
        ScanBudget budget)
    {
        try
        {
            var path = PathTools.NormalizeFilesystemPathForComparison(directory.FullName);
            if (path == null || _installed.HasOtherOwnerAbove(path, null, out _) ||
                UninstallToolsGlobalConfig.IsSystemDirectory(directory, File.GetAttributes(directory.FullName))) return;
            var occupied = _installed.HasOtherOwnerBelow(path, null);
            var children = new List<Pending>();
            var data = new Contents();
            if (!Read(directory, children, ref data, beforeRead, budget, 0)) return;
            var split = occupied || (children.Count != 0 && data.Files == 0 && !Questionable(directory.Name) &&
                                     !InUse(directory.Name));
            if (!split)
            {
                if (ReadDescendants(children, ref data, beforeRead, budget))
                    results.Add(Candidate(directory, data, 0));
                return;
            }

            var start = results.Count;
            var showChildren = occupied;
            foreach (var (child, _) in children)
            {
                try
                {
                    var childPath = PathTools.NormalizeFilesystemPathForComparison(child.FullName);
                    if (childPath == null || _installed.HasOtherOwnerBelow(childPath, null) ||
                        _installed.HasOtherOwnerAbove(childPath, null, out _) ||
                        UninstallToolsGlobalConfig.IsSystemDirectory(child, File.GetAttributes(child.FullName)))
                    {
                        showChildren = true;
                        continue;
                    }
                    var product = new Contents();
                    var nested = new List<Pending>();
                    // A publisher's children are reviewed as separate removal roots.
                    if (!Read(child, nested, ref product, beforeRead, budget, 0) ||
                        !ReadDescendants(nested, ref product, beforeRead, budget))
                    {
                        showChildren = true;
                        continue;
                    }
                    showChildren |= product.Files != 0 || product.AtDepthLimit;
                    results.Add(Candidate(child, product, 1));
                }
                catch (Exception error) when (ExternalFailure.Path(error) && !budget.Exhausted)
                {
                    showChildren = true;
                    Report(child, error);
                }
            }
            if (showChildren) return;
            results.RemoveRange(start, results.Count - start);
            results.Add(Candidate(directory, data, 0));
        }
        catch (Exception error) when (ExternalFailure.Path(error) && !budget.Exhausted) { Report(directory, error); }
    }

    private struct Contents
    {
        internal long Files;
        internal bool Executables;
        internal bool Subdirectories;
        internal bool AtDepthLimit;
    }

    private readonly record struct Pending(DirectoryInfo Directory, int Depth);
    private readonly record struct Entry(DirectoryInfo? Directory, bool Blocked, bool Executable, int NameLength);

    private static bool Read(DirectoryInfo directory, List<Pending> pending, ref Contents contents,
        Action<DirectoryInfo>? beforeRead, ScanBudget budget, int depth)
    {
        budget.EnterDirectory(depth);
        contents.AtDepthLimit |= depth == ScanBudget.MaxDepth;
        if (IsBlocked(directory)) return false;
        beforeRead?.Invoke(directory);
        var entries = new FileSystemEnumerable<Entry>(directory.FullName, static (ref FileSystemEntry item) =>
        {
            if ((item.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0)
                return new Entry(null, true, false, 0);
            return item.IsDirectory
                ? new Entry((DirectoryInfo)item.ToFileSystemInfo(), false, false, item.FileName.Length)
                : new Entry(null, false, WindowsTools.HasExecutableExtension(item.FileName, includeLibraries: true), item.FileName.Length);
        }, new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });

        foreach (var item in entries)
        {
            if (item.Blocked) return false;
            budget.Count(2L * (directory.FullName.Length + 1 + item.NameLength));
            if (item.Directory != null)
            {
                contents.Subdirectories = true;
                pending.Add(new Pending(item.Directory, depth + 1));
            }
            else
            {
                contents.Files++;
                contents.Executables |= item.Executable;
            }
        }
        return true;
    }

    private static bool ReadDescendants(List<Pending> pending, ref Contents contents,
        Action<DirectoryInfo>? beforeRead, ScanBudget budget)
    {
        while (pending.Count > 0)
        {
            var (directory, depth) = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if (!Read(directory, pending, ref contents, beforeRead, budget, depth)) return false;
        }
        return true;
    }

    private bool InUse(string name) => name.ContainsAny(_names, StringComparison.OrdinalIgnoreCase);
    private static bool Questionable(string name) =>
        name.ContainsAny(UninstallToolsGlobalConfig.QuestionableDirectoryNames, StringComparison.OrdinalIgnoreCase);

    private FileSystemJunk Candidate(DirectoryInfo directory, Contents data, int level)
    {
        var item = new FileSystemJunk(directory, null, this);
        item.Confidence.Add(data.Files == 0 ? ConfidenceRecords.IsEmptyFolder :
            data.Executables ? ConfidenceRecords.ExecutablesArePresent : ConfidenceRecords.FilesArePresent);
        if (directory.Name.ContainsAny(_publishers, StringComparison.OrdinalIgnoreCase))
            item.Confidence.Add(ConfidenceRecords.PublisherIsStillUsed);
        if (InUse(directory.Name)) item.Confidence.Add(ConfidenceRecords.ProgramNameIsStillUsed);
        if (Questionable(directory.Name)) item.Confidence.Add(ConfidenceRecords.QuestionableDirectoryName);
        if (data.Files > 100) item.Confidence.Add(ConfidenceRecords.ManyFilesArePresent);
        item.Confidence.Add(level * -2);
        if (!data.Subdirectories) item.Confidence.Add(ConfidenceRecords.FolderHasNoSubdirectories);
        return item;
    }

    private void Report(DirectoryInfo directory, Exception error)
    {
        var failure = new IOException($"Failed to scan directory {directory.FullName}: {error.Message}", error);
        Trace.WriteLine(failure);
        reportError?.Invoke(failure);
    }
}
