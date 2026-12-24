#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using Klocman;
using UninstallTools.Factory.Json;
using UninstallTools.Properties;
using UninstallTools.Uninstaller;
using FileSnapshot = UninstallTools.Uninstaller.PackageRemoval.FileSnapshot;

namespace UninstallTools.Factory;

internal sealed partial class ScoopFactory : LocalPackageFactory
{
    public override string DisplayName => Localisation.Progress_AppStores_Scoop;

    internal override List<ApplicationUninstallerEntry> Scan(Action<Exception>? report, CancellationToken token)
    {
        var (user, global) = PackageLocations.Scoop();
        return Read(user, global, report, token);
    }

    internal static string Shim(string root) => Path.Combine(root, "shims", "scoop.ps1");

    internal static List<ApplicationUninstallerEntry> Read(string user, string global,
        Action<Exception>? report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(Shim(user))) return [];
        if (string.Equals(user, global, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scoop user and global directories must be distinct.");

        var manager = new FileSnapshot(Shim(user));
        var budget = NewCatalog();
        var results = new List<ApplicationUninstallerEntry>();
        ReadDirectory(budget, Path.Combine(user, "apps"), f => ReadPackage(f, budget, manager, false), results, report, token);
        ReadDirectory(budget, Path.Combine(global, "apps"), f => ReadPackage(f, budget, manager, true), results, report, token);
        return results;
    }

    private static ApplicationUninstallerEntry? ReadPackage(DirectoryInfo app, ScanBudget budget, FileSnapshot manager, bool global)
    {
        // "scoop uninstall scoop" removes *every* app in the selected scope.
        if (app.Name.Equals("scoop", StringComparison.OrdinalIgnoreCase) || InstallRecord(app, budget) is not { } record)
            return null;

        var manifestFile = new FileSnapshot(Manifest(record));
        var package = new PackageRemoval(app, manager, new FileSnapshot(record), manifestFile, global);
        var install = Load(record, budget, JsonContext.Default.Install);
        var manifest = Load(manifestFile.Path, budget, JsonContext.Default.ManifestData);
        var directory = Path.GetDirectoryName(record)!;
        if (string.IsNullOrWhiteSpace(manifest.Version) || manifest.Version is "." or ".." ||
            manifest.Version.AsSpan().ContainsAny(Path.GetInvalidFileNameChars()))
            throw new InvalidDataException("Expected a valid Scoop version.");

        Binaries? binaries = null;
        if (install.Architecture != null)
            manifest.Architecture?.TryGetValue(install.Architecture, out binaries);
        var executables = new List<string>();
        string? icon = null;
        AddFiles(binaries?.Bin ?? manifest.Bin);
        AddFiles(binaries?.Shortcuts ?? manifest.Shortcuts);
        return new ApplicationUninstallerEntry
        {
            RawDisplayName = global ? app.Name + " (Scoop --global)" : app.Name,
            RatingId = "Scoop " + app.Name,
            CacheIdOverride = (global ? "Scoop:global:" : "Scoop:user:") + app.Name,
            DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(manifest.Version),
            InstallDate = File.GetLastWriteTime(record),
            InstallLocation = app.FullName,
            WebsiteText = manifest.Homepage,
            SortedExecutables = executables.ToArray(),
            DisplayIcon = icon ?? (executables.Count == 0 ? null : executables[0]),
            UninstallerKind = UninstallerType.PowerShell,
            Package = package,
            UninstallString = package.DisplayCommand
        };

        void AddFiles(string[]? files)
        {
            if (files == null) return;
            foreach (var file in files)
            {
                budget.Count();
                if (Path.IsPathRooted(file) || file.AsSpan().Contains(':')) continue;
                var path = Path.GetFullPath(file, directory);
                if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    FileSystemGuard.HasLink(path) || !File.Exists(path)) continue;
                if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) icon ??= path;
                else if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !executables.Contains(path))
                    executables.Add(path);
            }
        }
    }

    internal static string? InstallRecord(DirectoryInfo app, ScanBudget? budget = null)
    {
        var current = new DirectoryInfo(Path.Combine(app.FullName, "current"));
        if (current.LinkTarget != null)
        {
            if (current.ResolveLinkTarget(false) is not DirectoryInfo target ||
                !string.Equals(target.Parent?.FullName, app.FullName, StringComparison.OrdinalIgnoreCase) ||
                FileSystemGuard.HasLink(target.FullName))
                throw new IOException("The current Scoop version redirects outside its package.");
            return Record(target);
        }
        if (current.Exists) return Record(current);

        // With no_junction Scoop selects the most recently installed version.
        FileInfo? latest = null;
        budget ??= NewCatalog();
        foreach (var version in app.EnumerateDirectories())
        {
            budget.Count();
            if ((version.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (version.Name[0] == '_' && version.Name.Contains(".old", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (Record(version) is not { } path) continue;
            var file = new FileInfo(path);
            if (latest == null || latest.LastWriteTimeUtc < file.LastWriteTimeUtc) latest = file;
        }
        return latest?.FullName;

        static string? Record(DirectoryInfo directory)
        {
            var record = Path.Combine(directory.FullName, "scoop-install.json");
            if (File.Exists(record)) return record;
            record = Path.Combine(directory.FullName, "install.json");
            return File.Exists(record) ? record : null;
        }
    }

    internal static string Manifest(string record)
    {
        var directory = Path.GetDirectoryName(record)!;
        var path = Path.Combine(directory, "scoop-manifest.json");
        return File.Exists(path) ? path : Path.Combine(directory, "manifest.json");
    }

    private static T Load<T>(string path, ScanBudget budget, JsonTypeInfo<T> type) where T : class
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > ManifestBytes) throw new InvalidDataException("Scoop manifest is too large.");
        budget.Count(stream.Length);
        return JsonSerializer.Deserialize(stream, type) ?? throw new InvalidDataException("Invalid Scoop manifest.");
    }

    private sealed record Install(string? Architecture);

    private class Binaries
    {
        [JsonConverter(typeof(DynamicStringArrayConverter))]
        public string[]? Bin { get; init; }

        [JsonConverter(typeof(DynamicStringArrayConverter))]
        public string[]? Shortcuts { get; init; }
    }

    private sealed class ManifestData : Binaries
    {
        public string? Version { get; init; }
        public string? Homepage { get; init; }
        public Dictionary<string, Binaries>? Architecture { get; init; }
    }

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, MaxDepth = 16)]
    [JsonSerializable(typeof(Install))]
    [JsonSerializable(typeof(ManifestData))]
    private sealed partial class JsonContext : JsonSerializerContext;
}
