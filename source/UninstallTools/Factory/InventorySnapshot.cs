#nullable enable annotations
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk;

namespace UninstallTools.Factory;

public sealed class InventorySnapshot
{
    public static readonly InventorySnapshot Empty = new([], false);
    // Retain the settings that determine inventory membership, not the live options,
    // their callbacks or caller-owned collections.
    private readonly record struct SourceFlags(bool Registry, bool Drives, bool WinFeatures, bool QuietCommands,
        bool Chocolatey, bool Scoop, bool AutoDetectRoots, bool Removable, bool Steam, bool Oculus, bool Store)
    {
        internal static SourceFlags Capture(ApplicationDiscoveryOptions options) => new(
            options.ScanRegistry, options.ScanDrives, options.ScanWinFeatures, options.GenerateQuietCommands,
            options.ScanChocolatey, options.ScanScoop, options.AutoDetectCustomProgramFiles,
            options.AutoDetectScanRemovable, options.ScanSteam, options.ScanOculus, options.ScanStoreApps);
    }

    private SourceFlags? Sources { get; init; }

    internal InventorySnapshot(IEnumerable<ApplicationUninstallerEntry> entries, bool complete)
    {
        Entries = Array.AsReadOnly(entries.ToArray());
        _complete = complete;
    }

    public IReadOnlyList<ApplicationUninstallerEntry> Entries { get; }
    private readonly bool _complete;
    public bool Complete => _complete && Warnings.Count == 0;
    public bool CanClean => Complete && Entries.Count != 0;
    public IReadOnlyList<Exception> Warnings { get; private init; } = [];
    public IReadOnlyCollection<string> CustomProgramFiles { get; private init; } = [];

    public static InventorySnapshot ForPublication(InventorySnapshot? result, Exception? error, bool invalidated) =>
        error == null && !invalidated && result != null ? result : Empty;

    public ApplicationUninstallerEntry ResolveManualTarget(ApplicationUninstallerEntry selected)
    {
        if (Entries.Contains(selected)) return selected;
        bool SameIdentity(ApplicationUninstallerEntry entry)
        {
            if (entry.UninstallerKind != selected.UninstallerKind) return false;
            if (!string.IsNullOrWhiteSpace(selected.RegistryPath))
            {
                if (!string.Equals(entry.RegistryPath, selected.RegistryPath, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (selected.BundleProviderKey != Guid.Empty) return entry.BundleProviderKey == selected.BundleProviderKey;
                return string.Equals(entry.DisplayName, selected.DisplayName, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(entry.Publisher, selected.Publisher, StringComparison.OrdinalIgnoreCase);
            }
            if (selected.BundleProviderKey != Guid.Empty)
                return entry.BundleProviderKey == selected.BundleProviderKey;
            return !string.IsNullOrWhiteSpace(selected.RatingId) && selected.RatingId == entry.RatingId &&
                   !string.IsNullOrWhiteSpace(selected.UninstallString) && selected.UninstallString == entry.UninstallString;
        }

        var matches = Entries.Where(SameIdentity).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : selected;
    }

    public bool CanRemoveFolders(IEnumerable<ApplicationUninstallerEntry> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        RemovalPolicy? policy = null;
        foreach (var entry in targets)
        {
            if (entry.UninstallerKind != UninstallerType.SimpleDelete) continue;
            if (!CanClean || !Entries.Contains(entry)) return false;
            policy ??= new RemovalPolicy(Entries, CustomProgramFiles);
            if (!policy.CanRemoveFolder(entry)) return false;
        }
        return true;
    }

    internal InventorySnapshot IncludingPickedApplications(IEnumerable<ApplicationUninstallerEntry> picked) =>
        new(Entries.Concat(picked).Distinct(), CanClean)
        {
            Sources = Sources, CustomProgramFiles = CustomProgramFiles, Warnings = Warnings
        };

    public bool Matches(ApplicationDiscoveryOptions current) =>
        current?.CustomProgramFiles != null && Sources == SourceFlags.Capture(current) &&
        CustomProgramFiles.SequenceEqual(current.CustomProgramFiles, StringComparer.OrdinalIgnoreCase);

    public static InventorySnapshot Discover(ApplicationDiscoveryOptions options, string directory,
        Func<Action<Exception>, IEnumerable<ApplicationUninstallerEntry>> discover)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(discover);
        var sources = SourceFlags.Capture(options);
        var roots = Array.AsReadOnly(options.CustomProgramFiles?.ToArray() ??
            throw new ArgumentException("Custom program directories are required", nameof(options)));
        var warnings = new ConcurrentQueue<Exception>();
        var helpers = ApplicationUninstallerFactory.GetRequiredHelperFileNames(options).ToArray();
        var available = helpers.Where(file => File.Exists(Path.Combine(directory, file))).ToArray();

        var entries = discover(warnings.Enqueue).ToArray();
        foreach (var file in helpers)
            if (!available.Contains(file) || !File.Exists(Path.Combine(directory, file)))
                warnings.Enqueue(new FileNotFoundException(file, file));

        return new InventorySnapshot(entries, sources.Registry)
        {
            Sources = sources,
            CustomProgramFiles = roots,
            Warnings = Array.AsReadOnly(warnings.ToArray())
        };
    }
}
