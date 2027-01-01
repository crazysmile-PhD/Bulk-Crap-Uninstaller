#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace UninstallTools.Lists;

public sealed class UninstallList : ITestEntry
{
    public UninstallList()
    {
    }

    public UninstallList(IEnumerable<Filter> items)
    {
        AddItems(items);
    }

    internal List<Filter> Filters { get; } = [];

    internal bool HasValidFilters => Filters.TrueForAll(static filter => !filter.Enabled || filter.IsValid);

    public bool CanUninstall => Enabled && Filters.Exists(static filter => filter.Enabled && !filter.Exclude) && HasValidFilters;

    public bool? TestEntry(ApplicationUninstallerEntry input)
    {
        if (!Enabled || input == null) return null;
        var active = false;
        var hasInclude = false;
        var included = false;
        foreach (var filter in Filters)
        {
            hasInclude |= !filter.Exclude;
            if (!filter.Enabled) continue;
            active = true;
            var match = filter.TestEntry(input);
            if (!filter.IsValid || (filter.Exclude && match == true)) return false;
            if (!filter.Exclude && match == true) included = true;
        }
        return active ? !hasInclude || included : null;
    }

    public bool Enabled { get; set; } = true;

    public static UninstallList ReadFromFile(string fileName) => UninstallListDocument.Read(fileName);

    internal static bool CanExport(ApplicationUninstallerEntry item) =>
        !item.IsProtected && !string.IsNullOrWhiteSpace(item.DisplayName) &&
        (!string.IsNullOrWhiteSpace(item.RegistryPath) || !string.IsNullOrWhiteSpace(item.InstallLocation) ||
         (item.UninstallerKind == UninstallerType.WindowsFeature && item.UninstallPossible));

    internal static UninstallList? FromSelection(IEnumerable<ApplicationUninstallerEntry> entries)
    {
        var selection = entries.ToArray();
        if (selection.Length == 0 || !Array.TrueForAll(selection, CanExport)) return null;
        var list = new UninstallList();
        list.AddApplications(selection, exclude: false);
        return list.CanUninstall ? list : null;
    }

    internal bool AddApplications(IEnumerable<ApplicationUninstallerEntry> entries, bool exclude)
    {
        var changed = false;
        var byName = Filters.Where(static f => f.Enabled)
            .GroupBy(static f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.DisplayName)) continue;
            var selection = Filter.ForApplication(entry, exclude);
            if (!byName.TryGetValue(selection.Name, out var candidates))
                byName.Add(selection.Name, candidates = []);
            var existing = candidates.Find(selection.HasSameConditions);
            if (existing == null)
            {
                candidates.Add(selection);
                Filters.Add(selection);
                changed = true;
            }
            else if (existing.Exclude != exclude)
            {
                existing.Exclude = exclude;
                changed = true;
            }
        }
        return changed;
    }

    public void Add(Filter item)
    {
        Filters.Add(item);
    }

    public void AddItems(IEnumerable<Filter> items)
    {
        Filters.AddRange(items);
    }

    public void SaveToFile(string fileName) => UninstallListDocument.Save(fileName, this);
}
