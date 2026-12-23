using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstaller.Functions.ApplicationList;

// One discovery pass. WinForms applies its active filter directly to these rows.
internal sealed class InventorySnapshot
{
    internal static readonly InventorySnapshot Empty = new([], false);
    private ApplicationDiscoveryOptions Sources { get; init; }

    internal InventorySnapshot(IEnumerable<ApplicationUninstallerEntry> entries, bool complete)
    {
        Entries = Array.AsReadOnly(entries.ToArray());
        _complete = complete;
    }

    internal IReadOnlyList<ApplicationUninstallerEntry> Entries { get; }
    private readonly bool _complete;
    internal bool Complete => _complete && Warnings.Count == 0;
    internal bool CanClean => Complete && Entries.Count != 0;
    internal IReadOnlyList<Exception> Warnings { get; private init; } = [];
    internal IReadOnlyCollection<string> CustomProgramFiles => Sources?.CustomProgramFiles ?? [];

    internal static InventorySnapshot ForPublication(InventorySnapshot result, Exception error, bool invalidated) =>
        error == null && !invalidated && result != null ? result : Empty;

    // Scanners exclude the current entry by reference. Only rebind an explicit manual
    // selection to a unique, stable identity. A shared directory alone identifies nothing.
    internal ApplicationUninstallerEntry ResolveManualTarget(ApplicationUninstallerEntry selected)
    {
        if (Entries.Contains(selected)) return selected;
        bool SameIdentity(ApplicationUninstallerEntry entry)
        {
            if (entry.UninstallerKind != selected.UninstallerKind) return false;
            if (!string.IsNullOrWhiteSpace(selected.RegistryPath))
                return string.Equals(entry.RegistryPath, selected.RegistryPath, StringComparison.OrdinalIgnoreCase);
            if (selected.BundleProviderKey != Guid.Empty)
                return entry.BundleProviderKey == selected.BundleProviderKey;
            return !string.IsNullOrWhiteSpace(selected.RatingId) && selected.RatingId == entry.RatingId &&
                   !string.IsNullOrWhiteSpace(selected.UninstallString) && selected.UninstallString == entry.UninstallString;
        }

        var matches = Entries.Where(SameIdentity).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : selected;
    }

    internal bool Matches(ApplicationDiscoveryOptions current) =>
        Sources != null &&
        Sources.ScanRegistry == current.ScanRegistry && Sources.ScanDrives == current.ScanDrives &&
        Sources.ScanPreDefined == current.ScanPreDefined && Sources.ScanSteam == current.ScanSteam &&
        Sources.ScanOculus == current.ScanOculus && Sources.ScanStoreApps == current.ScanStoreApps &&
        Sources.ScanWinUpdates == current.ScanWinUpdates && Sources.ScanWinFeatures == current.ScanWinFeatures &&
        Sources.ScanChocolatey == current.ScanChocolatey && Sources.ScanScoop == current.ScanScoop &&
        Sources.AutoDetectCustomProgramFiles == current.AutoDetectCustomProgramFiles &&
        Sources.AutoDetectScanRemovable == current.AutoDetectScanRemovable &&
        CustomProgramFiles.SequenceEqual(current.CustomProgramFiles, StringComparer.OrdinalIgnoreCase);

    internal static InventorySnapshot Discover(ApplicationDiscoveryOptions options, string directory,
        Func<Action<Exception>, IEnumerable<ApplicationUninstallerEntry>> discover)
    {
        var warnings = new ConcurrentQueue<Exception>();
        void Require(bool enabled, string file)
        {
            if (enabled && !File.Exists(Path.Combine(directory, file)))
                warnings.Enqueue(new FileNotFoundException(file, file));
        }

        Require(options.ScanSteam, "SteamHelper.exe");
        Require(options.ScanOculus, "OculusHelper.exe");
        Require(options.ScanStoreApps, "StoreAppHelper.exe");
        Require(options.ScanPreDefined, "ScriptHelper.exe");
        Require(options.ScanWinUpdates, "WinUpdateHelper.exe");

        // Materialize before checking warnings. Independent sources can report concurrently.
        return new InventorySnapshot(discover(warnings.Enqueue), options.ScanRegistry)
        {
            Sources = options,
            Warnings = warnings.ToArray()
        };
    }
}
