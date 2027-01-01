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
        Advanced is not { Enabled: true, HasValidFilters: false };

    internal string? EmptyMessage(bool anyUninstallers) => !IsValid()
        ? UninstallTools.Properties.Localisation.UninstallListEditor_InvalidFilter
        : anyUninstallers ? Localisable.SearchNothingFoundMessage : null;

    // The basic view and the editable list must use the same exclusion rules.
    private static readonly (Func<Settings, bool> Hide, string Name, FilterCondition Condition)[] Exclusions =
    [
        (s => s.FilterHideMicrosoft, "Published by Microsoft",
            new("Microsoft", ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.Publisher))),
        (s => !s.FilterShowStoreApps, "Store Apps",
            new(nameof(UninstallerType.StoreApp), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))),
        (s => !s.FilterShowWinFeatures, "Windows Features",
            new(nameof(UninstallerType.WindowsFeature), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))),
        (s => !s.AdvancedDisplayOrphans, "Orphaned apps", IsTrue(nameof(ApplicationUninstallerEntry.IsOrphaned))),
        (s => !s.FilterShowProtected, "Protected apps", IsTrue(nameof(ApplicationUninstallerEntry.IsProtected))),
        (s => !s.FilterShowSystemComponents, "System Components", IsTrue(nameof(ApplicationUninstallerEntry.SystemComponent))),
        (s => !s.FilterShowUpdates, "Updates", IsTrue(nameof(ApplicationUninstallerEntry.IsUpdate)))
    ];

    private static FilterCondition IsTrue(string field) => new(bool.TrueString, ComparisonMethod.Equals, field);

    internal IEnumerable<Filter> GenerateEquivalentFilter()
    {
        var results = new List<Filter>();
        if (!string.IsNullOrEmpty(Search.FilterText))
            results.Add(new Filter(Search.FilterText, false, (FilterCondition)Search.Clone()));
        foreach (var (hide, name, condition) in Exclusions)
            if (hide(settings)) results.Add(new Filter(name, true, (FilterCondition)condition.Clone()));
        return results;
    }

    internal bool Matches(ApplicationUninstallerEntry entry)
    {
        if (Advanced is { } list)
        {
            // An empty editor is unrestricted, but never authorizes a batch.
            if (!list.Enabled || list.Filters.Count != 0 && list.TestEntry(entry) != true) return false;
        }
        else
        {
            foreach (var (hide, _, condition) in Exclusions)
                if (hide(settings) && condition.TestEntry(entry) == true) return false;
        }

        return string.IsNullOrEmpty(Search.FilterText) || Search.TestEntry(entry) == true;
    }
}
