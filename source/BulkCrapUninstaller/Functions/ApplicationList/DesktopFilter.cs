#nullable enable
using System;
using System.Collections.Generic;
using BulkCrapUninstaller.Properties;
using ModelList;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Functions.ApplicationList;

internal sealed class DesktopFilter(Settings settings)
{
    internal FilterCondition Search { get; } = new();
    internal UninstallList? Advanced { get; set; }

    internal void Attach(RowProjection<ApplicationUninstallerEntry> rows)
    {
        rows.Filter = Matches;
        rows.FilterIsValid = IsValid;
    }

    private bool IsValid() =>
        (string.IsNullOrEmpty(Search.FilterText) || Search.IsValid) &&
        (Advanced == null || !Advanced.Enabled || Advanced.Filters.TrueForAll(f => !f.Enabled || f.IsValid));

    internal string? EmptyMessage(bool anyUninstallers) => !IsValid()
        ? UninstallTools.Properties.Localisation.UninstallListEditor_InvalidFilter
        : anyUninstallers ? Localisable.SearchNothingFoundMessage : null;

    internal IEnumerable<Filter> GenerateEquivalentFilter()
    {
        var results = new List<Filter>();

        if (!string.IsNullOrEmpty(Search.FilterText))
            results.Add(new Filter(Search.FilterText, false,
                (FilterCondition)Search.Clone()));

        if (settings.FilterHideMicrosoft)
            results.Add(new Filter("Published by Microsoft", true, new FilterCondition("Microsoft",
                ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.Publisher))));

        if (!settings.FilterShowStoreApps)
            results.Add(new Filter("Store Apps", true, new FilterCondition(nameof(UninstallerType.StoreApp),
                ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));

        if (!settings.FilterShowWinFeatures)
            results.Add(new Filter("Windows Features", true,
                new FilterCondition(nameof(UninstallerType.WindowsFeature),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));

        if (!settings.AdvancedDisplayOrphans)
            results.Add(new Filter("Orphaned apps", true, new FilterCondition(true.ToString(),
                ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned))));

        if (!settings.FilterShowProtected)
            results.Add(new Filter("Protected apps", true, new FilterCondition(true.ToString(),
                ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected))));

        if (!settings.FilterShowSystemComponents)
            results.Add(new Filter("System Components", true, new FilterCondition(true.ToString(),
                ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.SystemComponent))));

        if (!settings.FilterShowUpdates)
            results.Add(new Filter("Updates", true, new FilterCondition(true.ToString(),
                ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsUpdate))));

        return results;
    }

    internal bool Matches(ApplicationUninstallerEntry entry)
    {
        if (Advanced != null)
            // An empty editor has no restrictions. Saved lists still need explicit
            // inclusion rules to authorize command-line operations.
            return ((Advanced.Enabled && Advanced.Filters.Count == 0) || Advanced.TestEntry(entry) == true) &&
                   (string.IsNullOrEmpty(Search.FilterText) || Search.TestEntry(entry) == true);

        if (settings.FilterHideMicrosoft && !string.IsNullOrEmpty(entry.Publisher) &&
            entry.Publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!settings.FilterShowStoreApps && entry.UninstallerKind == UninstallerType.StoreApp)
            return false;

        if (!settings.FilterShowWinFeatures && entry.UninstallerKind == UninstallerType.WindowsFeature)
            return false;

        if (!settings.AdvancedDisplayOrphans && entry.IsOrphaned) return false;

        if (!settings.FilterShowProtected && entry.IsProtected) return false;

        if (!settings.FilterShowSystemComponents && entry.SystemComponent) return false;

        if (!settings.FilterShowUpdates && entry.IsUpdate) return false;

        if (string.IsNullOrEmpty(Search.FilterText)) return true;

        return Search.TestEntry(entry) == true;
    }
}
