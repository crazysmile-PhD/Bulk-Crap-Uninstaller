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
        "ApplicationPath", "JavaHome", "Path", "Path64", "pth", "PlayerPath", "AppPath", ""
    };

    private static readonly HashSet<string> ExecutableValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe64", "exe32", "Executable", "PathToExe", "ExePath"
    };

    private static readonly HashSet<string> CommandValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "UninstallString", "QuietUninstallString"
    };

    private static readonly HashSet<string> InstallRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "InstallDir", "InstallPath", "InstallLocation", "Install_Dir", "Install Directory", "InstDir",
        "Install folder", "Last Stable Install Path", "TARGETDIR"
    };

    internal readonly record struct Location(string Key, string Name, string? Path, bool Command, bool InstallRoot)
    {
        internal bool Within(string? root) => InstallRoot
            ? root != null && string.Equals(root, Path, StringComparison.OrdinalIgnoreCase)
            : PathTools.ContainsNormalizedPath(root, Path, true);
    }

    // Keep the inputs that justified this particular score, including locations in
    // skipped branches. A new review must never attach an old score to a changed tree.
    internal sealed class ScoredKey(string path, ApplicationUninstallerEntry target, SoftwareRegKeyScanner scanner,
        string? directory, HashSet<Location> evidence) : RegistryKeyJunk(path, target, scanner)
    {
        internal bool Matches(HashSet<Location> current) =>
            Source is SoftwareRegKeyScanner owner && Application is { } app &&
            string.Equals(owner.GetProductDirectory(app), directory, StringComparison.OrdinalIgnoreCase) &&
            evidence.SetEquals(current);
    }

    private sealed record Entry(string Path, string Name, int Depth, Location[] Locations, Lazy<Location[]>? Extra)
    {
        internal IEnumerable<Location> CoveredLocations => Extra == null ? Locations : Locations.Concat(Extra.Value);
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
                var skipped = depth == 2 ? children : children.Where(Excluded.Contains).ToArray();
                var extra = skipped.Length == 0 ? null : new Lazy<Location[]>(() => ReadCoveredLocations(path, skipped));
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

    private Location[] ReadCoveredLocations(string parent, string[] children)
    {
        var locations = new List<Location>();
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

    private static bool IsLocation(string name) =>
        InstallRoots.Contains(name) || DirectoryValues.Contains(name) || ExecutableValues.Contains(name) || CommandValues.Contains(name);

    internal static bool HasLocationField(RegistryKey key) => key.GetValueNames().Any(IsLocation);

    internal static IEnumerable<Location> ReadLocations(RegistryKey key)
    {
        foreach (var name in key.GetValueNames())
        {
            if (!IsLocation(name)) continue;
            string? value;
            try { value = key.GetStringSafe(name); }
            catch (InvalidDataException) { value = null; }
            var command = CommandValues.Contains(name);
            if (command)
                value = ProcessStartCommand.TryParse(value, out var parsed) &&
                    parsed.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? parsed.FileName : null;
            var path = PathTools.NormalizeFilesystemPathForComparison(value);
            if (path != null && (command || ExecutableValues.Contains(name)))
            {
                var separator = path.LastIndexOf('/', StringComparison.Ordinal);
                path = separator > 0 ? path[..separator] : null;
            }

            // Unknown values must veto a whole-tree recommendation too. A command
            // on its own is not proof that an application owns the containing key.
            yield return new Location(key.Name, name, path, command, InstallRoots.Contains(name));
        }
    }

    private string? GetProductDirectory(ApplicationUninstallerEntry target)
    {
        var path = target.ConfirmedInstallLocation;
        var location = PathTools.NormalizeFilesystemPathForComparison(path);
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

        var entries = _entries.Value;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            _progress(entry.Path);
            var score = matcher.Match(entry.Name);
            var direct = entry.Locations.Any(x => !x.Command && x.Path != null && MatchesTarget(x.Path));
            if (score < 0 && !direct) continue;

            var evidence = new HashSet<Location>();
            var foreignOwner = false;
            var conflictingLocation = false;
            for (var j = i; j < entries.Count && (j == i || entries[j].Depth > entry.Depth); j++)
            {
                foreach (var value in entries[j].CoveredLocations)
                {
                    evidence.Add(value);
                    if (value.Path is not { } path)
                    {
                        conflictingLocation = true;
                        continue;
                    }
                    var matches = MatchesTarget(path);
                    if (!value.Within(location)) conflictingLocation = true;
                    if (_installations.HasOtherOwnerAbove(path, target, out var host) &&
                        !(matches && PathTools.ContainsNormalizedPath(host, location, false)))
                        foreignOwner = true;
                }
                if (foreignOwner) break;
            }
            if (foreignOwner) continue;

            var node = new ScoredKey(entry.Path, target, this, location, evidence);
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
