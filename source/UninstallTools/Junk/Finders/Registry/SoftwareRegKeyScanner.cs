/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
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

    private sealed record Entry(string Path, string Name, int Depth, string[] Locations, Lazy<string[]>? Extra)
    {
        internal IEnumerable<string> CoveredLocations => Extra == null ? Locations : Locations.Concat(Extra.Value);
    }
    private readonly string[] _roots;
    private readonly string[] _programRoots;
    private PathOwnershipIndex _installations = new();
    private Lazy<List<Entry>>? _entries;
    private Action<string> _progress = _ => { };

    public SoftwareRegKeyScanner() : this(DefaultRoots()) { }

    internal static SoftwareRegKeyScanner ForProgramRoots(IEnumerable<string> programRoots) =>
        new(DefaultRoots(), programRoots);

    internal SoftwareRegKeyScanner(IEnumerable<string> roots, IEnumerable<string>? programRoots = null)
    {
        _roots = roots.ToArray();
        _programRoots = (programRoots ?? UninstallToolsGlobalConfig.StockProgramFiles).ToArray();
    }

    internal static bool IsExcluded(string name) => Excluded.Contains(name);

    internal static IEnumerable<string> DefaultRoots()
    {
        return [KeyLm, KeyCu, KeyLm + Wow, KeyCu + Wow];
    }

    public override string CategoryName => Localisation.Junk_Registry_GroupName;

    public override void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        => Setup(allUninstallers, error => throw error, _ => { });

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers,
        Action<Exception> reportError, Action<string> reportProgress)
    {
        ArgumentNullException.ThrowIfNull(allUninstallers);
        base.Setup(allUninstallers);
        _progress = reportProgress;
        _installations = new PathOwnershipIndex();
        foreach (var app in allUninstallers)
            _installations.Add(PathTools.NormalizeFilesystemPathForComparison(app.InstallLocation), app);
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
            children = key.GetSubKeyNames();
            if (depth >= 0)
            {
                // Only inspect out-of-scope branches if a candidate would remove them.
                // Cache their evidence across the batch, but never nominate them directly.
                var skipped = depth == 2 ? children : children.Where(Excluded.Contains).ToArray();
                var extra = skipped.Length == 0 ? null : new Lazy<string[]>(() => ReadCoveredLocations(path, skipped));
                entries.Add(new Entry(path, path[(path.LastIndexOf('\\', StringComparison.Ordinal) + 1)..],
                    depth, ReadLocations(key).ToArray(), extra));
            }
            if (depth == 2) return;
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

    private string[] ReadCoveredLocations(string parent, string[] children)
    {
        var locations = new List<string>();
        foreach (var name in children)
        {
            var path = parent + "\\" + name;
            using var child = RegistryTools.OpenRegistryKey(path) ??
                throw new IOException($"Registry key disappeared during inspection: {path}");
            RegistryTree.Visit(child, key =>
            {
                _progress(key.Name);
                locations.AddRange(ReadLocations(key));
            });
        }
        return locations.ToArray();
    }

    // A malformed location field must not qualify a key as pathless.
    internal static bool HasLocationField(RegistryKey key) =>
        key.GetValueNames().Any(name => DirectoryValues.Contains(name) || ExecutableValues.Contains(name) ||
            name.Equals("InstallLocation", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("InstallPath", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("UninstallString", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("QuietUninstallString", StringComparison.OrdinalIgnoreCase));

    internal static IEnumerable<string> ReadLocations(RegistryKey key)
    {
        foreach (var name in key.GetValueNames())
        {
            var executable = ExecutableValues.Contains(name);
            if (!executable && !DirectoryValues.Contains(name)) continue;
            var path = PathTools.NormalizeFilesystemPathForComparison(key.GetStringSafe(name));
            if (path == null) continue;
            if (executable)
            {
                var separator = path.LastIndexOf('/', StringComparison.Ordinal);
                if (separator <= 0) continue;
                path = path[..separator];
            }
            yield return path;
        }
    }

    private string? GetProductDirectory(ApplicationUninstallerEntry target)
    {
        var path = target.ConfirmedInstallLocation;
        var location = PathTools.NormalizeFilesystemPathForComparison(path);
        // A drive, a shared programs directory or its parent could match every product below it.
        if (location == null || path == null) return null;
        path = Path.GetFullPath(path.Trim().Trim('"'));
        if (Path.GetDirectoryName(path) == null || UninstallToolsGlobalConfig.IsKnownFolder(path) ||
            PathTools.IsFilesystemPathInsideBasePath(UninstallToolsGlobalConfig.WindowsDirectory, path, true) ||
            _programRoots.Any(root => PathTools.IsFilesystemPathInsideBasePath(path, root, true)))
            return null;
        return location;
    }

    public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_entries == null) throw new InvalidOperationException("Set up the scanner before scanning for leftovers.");
        var matcher = new ProductNameMatcher(target);
        var location = GetProductDirectory(target);
        var prefix = location + "/";
        bool MatchesTarget(string path) => location != null &&
            (path.Equals(location, StringComparison.OrdinalIgnoreCase) || path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        // Each hive must supply its own evidence. A matching path in HKCU does not
        // establish ownership of the same relative key in another registry view.
        var entries = _entries.Value;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            _progress(entry.Path);
            var score = matcher.Match(entry.Name);
            var direct = entry.Locations.Length != 0 && entry.Locations.Any(MatchesTarget);
            if (score < 0 && !direct) continue;

            // The snapshot is in pre-order. A child can veto deletion of its ancestors,
            // but evidence for the child alone must never nominate an entire vendor key.
            var foreignOwner = false;
            var conflictingLocation = false;
            for (var j = i; j < entries.Count && (j == i || entries[j].Depth > entry.Depth); j++)
            {
                foreach (var path in entries[j].CoveredLocations)
                {
                    var matches = MatchesTarget(path);
                    if (!matches) conflictingLocation = true;
                    if (_installations.HasOtherOwnerAbove(path, target, out var host) &&
                        !(matches && PathTools.ContainsNormalizedPath(host, location, false)))
                        foreignOwner = true;
                }
                if (foreignOwner) break;
            }
            if (foreignOwner) continue;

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
