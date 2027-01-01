using System;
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

// A profile is never a removal target. Each rule supplies a fingerprint of the file
// it verified, so even a same-length edit after the scan cancels that removal.
internal sealed class ProfileFile : IJunkSource
{
    private readonly string _path;
    private readonly byte[] _digest;
    private readonly Func<bool>? _ready;

    private ProfileFile(string path, byte[] digest, Func<bool>? ready)
    {
        _path = path;
        _digest = digest;
        _ready = ready;
    }

    public string CategoryName => Localisation.Junk_Drive_GroupName;

    internal bool Describes(FileSystemJunk item)
    {
        if (item.Path is not FileInfo || item.Application is not { } app || !RemovalPolicy.CanSuggestByName(app) ||
            !string.Equals(item.ReviewedPath, _path, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            if (!Eligible(_path) || _ready?.Invoke() == false) return false;
            using var input = File.OpenRead(_path);
            return ChromiumCodeCache.SingleLink(input) && _digest.AsSpan().SequenceEqual(SHA256.HashData(input));
        }
        catch (Exception error) when (ExternalFailure.Path(error)) { return false; }
    }

    internal static bool Eligible(string path) =>
        File.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) &&
        !RecoveryData.IsProtectedPath(path) && RemovalLocations.Default.Allows(path, directory: false);

    internal static IReadOnlyList<FileSystemJunk> Electron(ApplicationUninstallerEntry app, string product,
        string roaming, string home, ScanBudget budget)
    {
        var profile = Path.Combine(roaming, product);
        if (!Directory.Exists(profile) || FileSystemGuard.HasLink(profile) || !FolderRemoval.IsCandidate(profile) ||
            PathTools.IsFilesystemPathInsideBasePath(app.InstallLocation, profile, true) ||
            PathTools.IsFilesystemPathInsideBasePath(profile, app.InstallLocation, true)) return [];
        try
        {
            var files = new List<FileSystemJunk>();
            foreach (var (path, digest) in ProfileSettings.Find(profile, product, budget))
                Add(files, app, path, digest);
            if (product == "Code")
                foreach (var (path, digest, ready) in CodeExtensions.Find(profile, home, budget))
                    Add(files, app, path, digest, ready);
            return files;
        }
        catch (Exception error) when (!budget.Exhausted && ExternalFailure.Path(error))
        {
            Trace.WriteLine(error);
            return [];
        }
    }

    internal static IReadOnlyList<FileSystemJunk> Firefox(ApplicationUninstallerEntry app, string install,
        string local, string roaming, ScanBudget budget)
    {
        try
        {
            var files = new List<FileSystemJunk>();
            foreach (var (path, config, digest, registry, ambiguous) in FirefoxProfile.Find(install, local, roaming, budget))
                Add(files, app, path, digest, () => FirefoxProfile.Ready(config, install, path, registry), ambiguous);
            return files;
        }
        catch (Exception error) when (!budget.Exhausted && ExternalFailure.Path(error))
        {
            Trace.WriteLine(error);
            return [];
        }
    }

    private static void Add(List<FileSystemJunk> files, ApplicationUninstallerEntry app, string path,
        byte[] digest, Func<bool>? ready = null, bool ambiguous = false)
    {
        if (!Eligible(path)) return;
        var item = new FileSystemJunk(new FileInfo(path), app, new ProfileFile(path, digest, ready));
        item.Confidence.Add(ConfidenceRecords.ExplicitConnection with { Ambiguous = ambiguous });
        files.Add(item);
    }
}
