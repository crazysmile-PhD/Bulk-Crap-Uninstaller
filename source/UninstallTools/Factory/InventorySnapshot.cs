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

// A cleanup decision always refers to the full, unfiltered results of a single discovery pass.
public sealed class InventorySnapshot
{
    public static readonly InventorySnapshot Empty = new([], false);
    private ApplicationDiscoveryOptions? Sources { get; init; }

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
    public IReadOnlyCollection<string> CustomProgramFiles => Sources?.CustomProgramFiles ?? [];

    public static InventorySnapshot ForPublication(InventorySnapshot? result, Exception? error, bool invalidated) =>
        error == null && !invalidated && result != null ? result : Empty;

    // Scanners exclude the current entry by reference. Only rebind an explicit manual
    // selection to a unique, stable identity. A shared directory alone identifies nothing.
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

    // Folder-only removal cannot rely on an installer to protect shared components.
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

    // Only the explicit picker may supply newly discovered applications. Include
    // them alongside all registered owners for this review, never in the UI cache.
    internal InventorySnapshot IncludingPickedApplications(IEnumerable<ApplicationUninstallerEntry> picked) =>
        new(Entries.Concat(picked).Distinct(), CanClean) { Sources = Sources, Warnings = Warnings };

    public bool Matches(ApplicationDiscoveryOptions current) =>
        current != null && Sources != null &&
        Sources.ScanRegistry == current.ScanRegistry && Sources.ScanDrives == current.ScanDrives &&
        Sources.ScanWinFeatures == current.ScanWinFeatures &&
        ApplicationUninstallerFactory.GetRequiredHelperFileNames(Sources)
            .SequenceEqual(ApplicationUninstallerFactory.GetRequiredHelperFileNames(current)) &&
        Sources.ScanChocolatey == current.ScanChocolatey && Sources.ScanScoop == current.ScanScoop &&
        Sources.AutoDetectCustomProgramFiles == current.AutoDetectCustomProgramFiles &&
        Sources.AutoDetectScanRemovable == current.AutoDetectScanRemovable &&
        CustomProgramFiles.SequenceEqual(current.CustomProgramFiles, StringComparer.OrdinalIgnoreCase);

    public static InventorySnapshot Discover(ApplicationDiscoveryOptions options, string directory,
        Func<Action<Exception>, IEnumerable<ApplicationUninstallerEntry>> discover)
    {
        ArgumentNullException.ThrowIfNull(discover);
        var warnings = new ConcurrentQueue<Exception>();
        var helpers = ApplicationUninstallerFactory.GetRequiredHelperFileNames(options).ToArray();
        var available = helpers.Where(file => File.Exists(Path.Combine(directory, file))).ToArray();

        // Materialize before checking warnings. Independent sources can report concurrently.
        var entries = discover(warnings.Enqueue).ToArray();
        foreach (var file in helpers)
            if (!available.Contains(file) || !File.Exists(Path.Combine(directory, file)))
                warnings.Enqueue(new FileNotFoundException(file, file));

        return new InventorySnapshot(entries, options.ScanRegistry)
        {
            Sources = options,
            Warnings = warnings.ToArray()
        };
    }
}
