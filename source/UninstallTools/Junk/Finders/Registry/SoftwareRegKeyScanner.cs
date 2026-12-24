/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

public class SoftwareRegKeyScanner : JunkCreatorBase, IReportingJunkCreator
{
    internal const string KeyCu = @"HKEY_CURRENT_USER\SOFTWARE";
    internal const string KeyLm = @"HKEY_LOCAL_MACHINE\SOFTWARE";
    private const string VirtualStore = @"\Classes\VirtualStore\MACHINE\SOFTWARE";
    private const string Wow = @"\Wow6432Node";

    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Wow6432Node", "Windows", "Classes", "Clients", "RegisteredApplications"
    };

    private static readonly HashSet<string> DirectoryValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "InstallDir", "Install_Dir", "Install Directory", "InstDir", "ApplicationPath", "Install folder",
        "Last Stable Install Path", "TARGETDIR", "JavaHome", "Path", "Path64", "pth", "PlayerPath", "AppPath", ""
    };

    private static readonly HashSet<string> ExecutableValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe64", "exe32", "Executable", "PathToExe", "ExePath"
    };

    private sealed record Entry(string Path, string Name, int Depth, string[] Locations);
    private readonly string[] _roots;
    private Lazy<List<Entry>> _entries;
    private Action<string> _progress;

    public SoftwareRegKeyScanner() : this(DefaultRoots()) { }

    internal SoftwareRegKeyScanner(IEnumerable<string> roots) => _roots = roots.ToArray();

    private static IEnumerable<string> DefaultRoots()
    {
        string[] roots = [KeyLm, KeyCu, KeyCu + VirtualStore, KeyLm + VirtualStore];
        return ProcessTools.Is64BitProcess ? roots.Concat(roots.Select(path => path + Wow)) : roots;
    }

    public override string CategoryName => Localisation.Junk_Registry_GroupName;

    public override void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        => Setup(allUninstallers, error => throw error, _ => { });

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers,
        Action<Exception> reportError, Action<string> reportProgress)
    {
        base.Setup(allUninstallers);
        _progress = reportProgress;
        _entries = new Lazy<List<Entry>>(() =>
        {
            var entries = new List<Entry>();
            foreach (var root in _roots)
                Read(root, -1, entries, reportError);
            return entries;
        });
    }

    // Dispose each key before descending. Retain only the fields used for matching.
    private void Read(string path, int depth, List<Entry> entries, Action<Exception> reportError)
    {
        _progress(path);
        string[] children;
        try
        {
            using var key = RegistryTools.OpenRegistryKey(path);
            if (key == null) return;
            if (depth >= 0)
                entries.Add(new Entry(path, path[(path.LastIndexOf('\\') + 1)..], depth, ReadLocations(key).ToArray()));
            if (depth >= 2) return;
            children = key.GetSubKeyNames();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            reportError(new IOException($"Failed to scan registry key {path}: {error.Message}", error));
            return;
        }

        foreach (var child in children)
            if (!Excluded.Contains(child))
                Read(path + "\\" + child, depth + 1, entries, reportError);
    }

    private static IEnumerable<string> ReadLocations(RegistryKey key)
    {
        foreach (var name in key.GetValueNames())
        {
            var executable = ExecutableValues.Contains(name);
            if (!executable && !DirectoryValues.Contains(name)) continue;
            var path = PathTools.NormalizeFilesystemPathForComparison(key.GetStringSafe(name));
            if (path == null) continue;
            if (executable)
            {
                var separator = path.LastIndexOf('/');
                if (separator <= 0) continue;
                path = path[..separator];
            }
            yield return path;
        }
    }

    public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        var matcher = new ProductNameMatcher(target);
        var location = PathTools.NormalizeFilesystemPathForComparison(target.InstallLocation);
        var prefix = location + "/";
        // Each hive must supply its own evidence. A matching path in HKCU does not
        // establish ownership of the same relative key in HKLM or VirtualStore.
        foreach (var entry in _entries.Value)
        {
            _progress(entry.Path);
            var score = matcher.Match(entry.Name);
            var direct = false;
            var conflictingLocation = false;
            foreach (var path in entry.Locations)
            {
                if (location != null && (path.Equals(location, StringComparison.OrdinalIgnoreCase) ||
                                         path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    direct = true;
                else
                    conflictingLocation = true;
            }
            if (score < 0 && !direct) continue;

            var node = new RegistryKeyJunk(entry.Path, target, this);
            node.Confidence.AddRange(ConfidenceGenerators.GenerateConfidence(entry.Name, score,
                node.RegKeyParentPath, entry.Depth, target));
            if (direct) node.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            if (conflictingLocation)
                node.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);
            ConfidenceGenerators.TestForSimilarNames(target, AllUninstallers, [new(node, entry.Name)]);
            yield return node;
        }
    }
}
