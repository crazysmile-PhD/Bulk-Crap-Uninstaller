/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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

    // An exclusion-only list is useful for browsing, never for starting a batch uninstall.
    public bool CanUninstall => Enabled && Filters.Exists(static filter => filter.Enabled && !filter.Exclude)
        && Filters.TrueForAll(static filter => !filter.Enabled || filter.IsValid);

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

    internal void AddApplications(IEnumerable<ApplicationUninstallerEntry> entries, bool exclude)
    {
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
            }
            else existing.Exclude = exclude;
        }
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
