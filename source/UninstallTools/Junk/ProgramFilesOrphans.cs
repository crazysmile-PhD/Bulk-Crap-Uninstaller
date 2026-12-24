/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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
            foreach (var marker in entry.InstallerFiles ?? [])
                _installed.Add(PathTools.NormalizeFilesystemPathForComparison(marker), entry);
            _installed.Add(PathTools.NormalizeFilesystemPathForComparison(entry.UninstallerLocation), entry);
        }

        _names = inventory.Select(entry => entry.DisplayNameTrimmed).Where(name => name.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _publishers = inventory.Select(entry => entry.PublisherTrimmed).Where(name => name.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal IEnumerable<IJunkResult> FindAllJunk(Action<DirectoryInfo>? beforeRead = null) => FindAllJunk(_roots, beforeRead);

    internal IEnumerable<IJunkResult> FindAllJunk(IEnumerable<DirectoryInfo> roots, Action<DirectoryInfo>? beforeRead = null)
    {
        var results = new List<FileSystemJunk>();
        foreach (var root in roots)
        {
            try
            {
                if (FileSystemGuard.HasLink(root.FullName) || IsBlocked(root)) continue;
                beforeRead?.Invoke(root);
                foreach (var directory in root.EnumerateDirectories())
                    InspectProduct(directory, results, beforeRead);
            }
            catch (Exception error) when (ExternalFailure.Path(error)) { Report(root, error); }
        }
        return results;
    }

    private static bool IsBlocked(DirectoryInfo directory) =>
        (File.GetAttributes(directory.FullName) & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0;

    // A publisher directory can contain both a live product and an abandoned sibling.
    // Never nominate a container of a live product or open the live product to count files.
    private void InspectProduct(DirectoryInfo directory, List<FileSystemJunk> results, Action<DirectoryInfo>? beforeRead)
    {
        try
        {
            var path = PathTools.NormalizeFilesystemPathForComparison(directory.FullName);
            if (path == null || _installed.HasOtherOwnerAbove(path, null, out _) ||
                UninstallToolsGlobalConfig.IsSystemDirectory(directory, File.GetAttributes(directory.FullName))) return;
            var occupied = _installed.HasOtherOwnerBelow(path, null);
            var children = new List<DirectoryInfo>();
            var data = new Contents();
            if (!Read(directory, children, ref data, beforeRead)) return;
            var split = occupied || (children.Count != 0 && data.Files == 0 && !Questionable(directory.Name) &&
                                     !InUse(directory.Name));
            if (!split)
            {
                if (ReadDescendants(children, ref data, beforeRead))
                    results.Add(Candidate(directory, data, 0));
                return;
            }

            // Determine whether to show the publisher or individual products without
            // walking either tree twice. A failed or linked branch always vetoes the parent.
            var start = results.Count;
            var showChildren = occupied;
            foreach (var child in children)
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
                    var nested = new List<DirectoryInfo>();
                    if (!Read(child, nested, ref product, beforeRead) || !ReadDescendants(nested, ref product, beforeRead))
                    {
                        showChildren = true;
                        continue;
                    }
                    showChildren |= product.Files != 0;
                    results.Add(Candidate(child, product, 1));
                }
                catch (Exception error) when (ExternalFailure.Path(error))
                {
                    showChildren = true;
                    Report(child, error);
                }
            }
            if (showChildren) return;
            results.RemoveRange(start, results.Count - start);
            results.Add(Candidate(directory, data, 0));
        }
        catch (Exception error) when (ExternalFailure.Path(error)) { Report(directory, error); }
    }

    private struct Contents
    {
        internal long Files;
        internal bool Executables;
        internal bool Subdirectories;
    }

    private readonly record struct Entry(DirectoryInfo? Directory, bool Blocked, bool Executable);

    // The working set grows with pending folders, never with the number of files.
    // Include reparse points in enumeration so even a deeply nested one vetoes removal.
    private static bool Read(DirectoryInfo directory, List<DirectoryInfo> pending, ref Contents contents,
        Action<DirectoryInfo>? beforeRead)
    {
        if (IsBlocked(directory)) return false;
        beforeRead?.Invoke(directory);
        var entries = new FileSystemEnumerable<Entry>(directory.FullName, static (ref FileSystemEntry item) =>
        {
            if ((item.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0)
                return new Entry(null, true, false);
            return item.IsDirectory
                ? new Entry((DirectoryInfo)item.ToFileSystemInfo(), false, false)
                : new Entry(null, false, WindowsTools.HasExecutableExtension(item.FileName, includeLibraries: true));
        }, new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });

        foreach (var item in entries)
        {
            if (item.Blocked) return false;
            if (item.Directory != null)
            {
                contents.Subdirectories = true;
                pending.Add(item.Directory);
            }
            else
            {
                contents.Files++;
                contents.Executables |= item.Executable;
            }
        }
        return true;
    }

    private static bool ReadDescendants(List<DirectoryInfo> pending, ref Contents contents, Action<DirectoryInfo>? beforeRead)
    {
        while (pending.Count > 0)
        {
            var directory = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if (!Read(directory, pending, ref contents, beforeRead)) return false;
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
