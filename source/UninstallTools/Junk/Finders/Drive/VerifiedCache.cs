using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Drive;

// The containing profile is never evidence that *all* of its contents are disposable.
// Only individual files with the expected role and format are eligible for automatic removal.
internal sealed class VerifiedCache(string path, bool installer, Func<bool>? recheck = null) : IJunkSource
{
    private static readonly SearchValues<char> Hex = SearchValues.Create("0123456789abcdefABCDEF");
    public string CategoryName => Localisation.Junk_Drive_GroupName;

    private Evidence[] Proofs { get; init; } = [];

    private sealed record Evidence(string FileName, FileSystemGuard.Identity Identity, Func<bool>? Recheck)
    {
        internal static Evidence Capture(string file, Func<bool>? recheck = null)
        {
            if (!SafeFile(file) || FileSystemGuard.ReadIdentity(file, false) is not { } identity)
                throw new IOException($"Cannot verify cache evidence: {file}");
            return new Evidence(file, identity, recheck);
        }

        internal bool Valid(IReadOnlyDictionary<string, FileSystemGuard.Identity>? removed)
        {
            if (removed != null && removed.TryGetValue(FileName, out var prior) && prior == Identity)
            {
                // File.Exists also returns false for access errors. Require definite absence,
                // and never accept a replacement or a redirected parent.
                if (FileSystemGuard.HasLink(FileName)) return false;
                try { File.GetAttributes(FileName); }
                catch (FileNotFoundException) { return true; }
                catch (DirectoryNotFoundException) { return true; }
                return false;
            }
            return SafeFile(FileName) && FileSystemGuard.ReadIdentity(FileName, false) == Identity &&
                   (Recheck == null || Recheck());
        }
    }

    internal bool Describes(FileSystemJunk item, IReadOnlyDictionary<string, FileSystemGuard.Identity>? removed = null)
    {
        if (item.Path is not FileInfo || item.Application is not { } app || !RemovalPolicy.CanSuggestByName(app) ||
            !string.Equals(item.ReviewedPath, path, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            item.ValidateForRemoval();
            if (installer && !InstallerIdentity.Matches(path, app)) return false;
            foreach (var proof in Proofs)
                if (!proof.Valid(removed)) return false;
            return recheck == null || recheck();
        }
        catch (Exception ex) when (ExternalFailure.Path(ex)) { return false; }
    }

    internal static IReadOnlyList<FileSystemJunk> Browser(ApplicationUninstallerEntry app, string install,
        string local, string roaming, ScanBudget budget)
    {
        // The call which consumes the shared budget reports the incomplete scan.
        // Later targets must neither traverse again nor repeat the warning.
        if (budget.Exhausted) return [];
        var files = new List<FileSystemJunk>();
        try
        {
            foreach (var (entry, config) in FirefoxCache.Find(install, local, roaming, budget))
            {
                var source = new VerifiedCache(entry, false, () =>
                    FirefoxCache.Owned(config, install) && FirefoxCache.IsEntry(entry));
                var item = new FileSystemJunk(new FileInfo(entry), app, source);
                item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
                files.Add(item);
            }
        }
        catch (Exception ex) when (!budget.Exhausted && ExternalFailure.Path(ex))
        {
            Trace.WriteLine(ex);
            return [];
        }
        return files;
    }

    internal static IReadOnlyList<FileSystemJunk> Find(ApplicationUninstallerEntry app, string name,
        string root, bool local, ScanBudget budget, bool editor = false, bool updaterOnly = false)
    {
        var files = new List<FileSystemJunk>();
        if (string.IsNullOrWhiteSpace(app.RawDisplayName) || string.IsNullOrWhiteSpace(app.Publisher) ||
            !RemovalPolicy.CanSuggestByName(app) || budget.Exhausted) return files;
        var profile = Path.Combine(root, name);
        try
        {
            if (local && SafeFolder(Path.Combine(root, name + "-updater")) is { } updater)
            {
                foreach (var filename in new[] { "installer.exe", "setup.exe" })
                {
                    var package = Path.Combine(updater, filename);
                    if (SafeFile(package) && InstallerIdentity.Matches(package, app))
                    {
                        Add(package, true);
                        if (filename == "installer.exe")
                            AddMap(updater, package, [Evidence.Capture(package, () => InstallerIdentity.Matches(package, app))]);
                    }
                }
                if (SafeFolder(Path.Combine(updater, "pending")) is { } pending &&
                    UpdaterFiles.Pending(Path.Combine(pending, "update-info.json"), app) is { } staged)
                {
                    var manifest = Path.Combine(pending, "update-info.json");
                    var downloadValid = Unchanged(staged);
                    Evidence[] pair =
                    [
                        Evidence.Capture(staged, () => downloadValid() && InstallerIdentity.MatchesProduct(staged, app)),
                        Evidence.Capture(manifest, Unchanged(manifest))
                    ];
                    Add(staged, proofs: pair);
                    AddMap(pending, staged, pair);
                    Add(manifest, proofs: pair);
                }
            }

            if (updaterOnly || SafeFolder(profile) == null) return files;
            if (editor)
                foreach (var path in CodeCacheFiles.Find(profile, budget)) AddValidated(path);
            foreach (var path in ChromiumCodeCache.Find(profile, budget)) AddValidated(path);
            foreach (var folder in new[] { @"Cache\Cache_Data", "GPUCache", "DawnWebGPUCache", "DawnGraphiteCache", "GrShaderCache", "ShaderCache" })
            {
                if (SafeFolder(Path.Combine(profile, folder)) is not { } cache) continue;
                var index = Path.Combine(cache, "index");
                var data = Path.Combine(cache, "data_0");
                // Chromium blockfile format, net/disk_cache/blockfile/disk_format{,_base}.h.
                if (!IsIndex(index) || !IsData(data)) continue;
                Evidence[] headers =
                [
                    Evidence.Capture(index, () => IsIndex(index)),
                    Evidence.Capture(data, () => IsData(data))
                ];
                foreach (var file in Entries(cache))
                {
                    var leaf = Path.GetFileName(file);
                    if (leaf.Length == 6 && leaf.StartsWith("data_", StringComparison.Ordinal) &&
                        char.IsAsciiDigit(leaf[^1]) && IsData(file))
                        Add(file, recheck: () => IsData(file), proofs: headers);
                    else if (leaf.Length == 8 && leaf.StartsWith("f_", StringComparison.Ordinal) &&
                             leaf.AsSpan(2).IndexOfAnyExcept(Hex) < 0 && SafeFile(file))
                        Add(file, proofs: headers);
                }
                Add(index, proofs: headers);
            }

            // Electron app updates have a versioned ASAR and a Chromium pickle header.
            foreach (var file in Entries(profile))
            {
                var leaf = Path.GetFileName(file);
                if (leaf.Length > name.Length + 6 && leaf.StartsWith(name + "-", StringComparison.OrdinalIgnoreCase) &&
                    leaf.EndsWith(".asar", StringComparison.OrdinalIgnoreCase) &&
                    Version.TryParse(leaf.AsSpan(name.Length + 1, leaf.Length - name.Length - 6), out _) &&
                    SafeFile(file) && IsAppArchive(file)) Add(file, recheck: () => IsAppArchive(file));
            }

            if (name.Equals("SumatraPDF", StringComparison.OrdinalIgnoreCase) &&
                SafeFile(Path.Combine(profile, "SumatraPDF-settings.txt")) &&
                SafeFolder(Path.Combine(profile, "sumatrapdfcache")) is { } thumbnails)
            {
                Evidence[] settings = [Evidence.Capture(Path.Combine(profile, "SumatraPDF-settings.txt"))];
                foreach (var file in Entries(thumbnails))
                {
                    var leaf = Path.GetFileName(file);
                    if (leaf.Length == 36 && leaf.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                        leaf.AsSpan(0, 32).IndexOfAnyExcept(Hex) < 0 &&
                        IsThumbnail(file)) Add(file, recheck: () => IsThumbnail(file), proofs: settings);
                }
            }
            if (name.Equals("Audacity", StringComparison.OrdinalIgnoreCase) &&
                SafeFile(Path.Combine(profile, "audacity.cfg")) && SafeFile(Path.Combine(profile, "pluginregistry.cfg")))
            {
                var log = Path.Combine(profile, "lastlog.txt");
                if (SafeFile(log) && IsAudacityLog(log))
                    Add(log, recheck: () => IsAudacityLog(log), proofs:
                    [
                        Evidence.Capture(Path.Combine(profile, "audacity.cfg")),
                        Evidence.Capture(Path.Combine(profile, "pluginregistry.cfg"))
                    ]);
            }
        }
        catch (Exception ex) when (!budget.Exhausted && ExternalFailure.Path(ex))
        {
            Trace.WriteLine(ex);
            return [];
        }
        return files;

        string? SafeFolder(string folder) =>
            Directory.Exists(folder) && !FileSystemGuard.HasLink(folder) && FolderRemoval.IsCandidate(folder) &&
            !PathTools.IsFilesystemPathInsideBasePath(app.InstallLocation, folder, true) &&
            !PathTools.IsFilesystemPathInsideBasePath(folder, app.InstallLocation, true) ? folder : null;

        IEnumerable<string> Entries(string directory)
        {
            budget.EnterDirectory(0);
            foreach (var file in Directory.EnumerateFiles(directory, "*", FileSystemGuard.ScanOptions(SearchOption.TopDirectoryOnly)))
            {
                budget.Count(2L * file.Length);
                yield return file;
            }
        }

        void AddMap(string directory, string package, Evidence[] proofs)
        {
            var map = Path.Combine(directory, "current.blockmap");
            if (UpdaterFiles.BlockMap(map, new FileInfo(package).Length)) AddValidated(map, proofs);
        }

        void AddValidated(string file, Evidence[]? proofs = null)
        {
            if (SafeFile(file)) Add(file, recheck: Unchanged(file), proofs: proofs);
        }

        void Add(string file, bool package = false, Func<bool>? recheck = null, Evidence[]? proofs = null)
        {
            var source = new VerifiedCache(file, package, recheck) { Proofs = proofs ?? [] };
            var item = new FileSystemJunk(new FileInfo(file), app, source);
            item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            files.Add(item);
        }
    }

    internal static Func<bool> Unchanged(string file)
    {
        using var input = File.OpenRead(file);
        if (!ChromiumCodeCache.SingleLink(input)) throw new IOException($"Cannot verify this cache file: {file}");
        var digest = SHA256.HashData(input);
        return () =>
        {
            if (!SafeFile(file)) return false;
            using var current = File.OpenRead(file);
            return ChromiumCodeCache.SingleLink(current) && digest.AsSpan().SequenceEqual(SHA256.HashData(current));
        };
    }

    private static bool IsIndex(string path) => StartsWith(path, [0xc3, 0xca, 0x03, 0xc1]);
    private static bool IsData(string path) => StartsWith(path, [0xc3, 0xca, 0x04, 0xc1]);
    private static bool IsThumbnail(string path) => StartsWith(path, [137, 80, 78, 71, 13, 10, 26, 10]);

    private static bool SafeFile(string path) =>
        File.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) &&
        RemovalLocations.Default.Allows(path, directory: false);

    private static bool StartsWith(string path, ReadOnlySpan<byte> magic)
    {
        if (!SafeFile(path)) return false;
        using var input = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[magic.Length];
        return input.ReadAtLeast(prefix, prefix.Length, false) == prefix.Length && prefix.SequenceEqual(magic);
    }

    private static bool IsAppArchive(string path)
    {
        using var input = File.OpenRead(path);
        Span<byte> header = stackalloc byte[26];
        if (input.ReadAtLeast(header, header.Length, false) != header.Length ||
            BinaryPrimitives.ReadUInt32LittleEndian(header) != 4 || !header[16..].SequenceEqual("{\"files\":{"u8))
            return false;
        var size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var payload = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        var json = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        return size < input.Length - 8 && size >= 20 && payload == size - 4 &&
               json <= size - 8 && json >= size - 11;
    }

    private static bool IsAudacityLog(string path)
    {
        using var reader = File.OpenText(path);
        Span<char> buffer = stackalloc char[2048];
        return buffer[..reader.ReadBlock(buffer)].Contains("Audacity", StringComparison.OrdinalIgnoreCase);
    }
}
