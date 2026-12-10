using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UninstallTools;
using UninstallTools.Lists;

namespace BCU.Wpf.Services;

/// <summary>Reads and writes BCU lists and evaluates them against the current scan only.</summary>
public static class ApplicationListService
{
    public static UninstallList Import(string fileName)
    {
        if (new FileInfo(fileName).Length > 5 * 1024 * 1024)
            throw new InvalidDataException(AppLocalization.Text("ListTooLarge"));
        var list = UninstallList.ReadFromFile(fileName);
        Validate(list);
        return list;
    }

    public static void ExportList(string fileName, IEnumerable<ApplicationUninstallerEntry> entries)
    {
        var filters = entries.Where(x => x is not DemoApplicationEntry && !string.IsNullOrWhiteSpace(x.DisplayName))
            .Select(x =>
            {
                var conditions = new List<FilterCondition> { new(x.DisplayName, ComparisonMethod.Equals, nameof(x.DisplayName)) };
                if (!string.IsNullOrWhiteSpace(x.Publisher))
                    conditions.Add(new FilterCondition(x.Publisher, ComparisonMethod.Equals, nameof(x.Publisher)));
                if (!string.IsNullOrWhiteSpace(x.RegistryKeyName))
                    conditions.Add(new FilterCondition(x.RegistryKeyName, ComparisonMethod.Equals, nameof(x.RegistryKeyName)));
                return new Filter(x.DisplayName, false, conditions.ToArray());
            }).ToArray();
        if (filters.Length == 0) throw new InvalidOperationException(AppLocalization.Text("ListNoExport"));
        new UninstallList(filters).SaveToFile(fileName);
    }

    public static void ExportReport(string fileName, IEnumerable<ApplicationUninstallerEntry> entries, bool json)
    {
        var snapshot = entries.Where(x => x is not DemoApplicationEntry).ToArray();
        if (json) ApplicationEntrySerializer.SerializeApplicationEntriesToJson(fileName, snapshot);
        else ApplicationEntrySerializer.SerializeApplicationEntries(fileName, snapshot);
    }

    public static IReadOnlyList<ApplicationUninstallerEntry> FindMatches(UninstallList list, IEnumerable<ApplicationUninstallerEntry> entries)
    {
        var matcher = CreateMatcher(list);
        return entries.Where(x => x is not DemoApplicationEntry && matcher(x)).ToArray();
    }

    // Compile once per list, not once per row. Regexes have an execution limit even for imported lists.
    public static Func<ApplicationUninstallerEntry, bool> CreateMatcher(UninstallList list)
    {
        Validate(list);
        var filters = list.Filters.Select(CompileFilter).ToArray();
        return entry =>
        {
            if (!list.Enabled || entry == null || filters.Length == 0) return false;
            var includeSeen = false;
            var includeMatch = false;
            var excludeSeen = false;
            foreach (var filter in filters)
            {
                var matches = filter.Test(entry);
                if (filter.Exclude)
                {
                    excludeSeen = true;
                    if (matches == true) return false;
                }
                else
                {
                    includeSeen = true;
                    includeMatch |= matches == true;
                }
            }
            return includeSeen ? includeMatch : excludeSeen;
        };
    }

    private static void Validate(UninstallList list)
    {
        if (list?.Filters == null) throw new InvalidDataException(AppLocalization.Text("ListNoFilters"));
        if (list.Filters.Count > 1000 || list.Filters.Any(x => x == null || x.ComparisonEntries == null || x.ComparisonEntries.Count > 100))
            throw new InvalidDataException(AppLocalization.Text("ListInvalidFilters"));
    }

    private static (bool Exclude, Func<ApplicationUninstallerEntry, bool?> Test) CompileFilter(Filter filter)
    {
        var conditions = (filter.Enabled ? filter.ComparisonEntries : Enumerable.Empty<FilterCondition>())
            .Where(x => x != null && x.Enabled && !string.IsNullOrEmpty(x.FilterText))
            .Select(CompileCondition).ToArray();
        return (filter.Exclude, entry =>
        {
            var any = false;
            foreach (var condition in conditions)
            {
                var result = condition(entry);
                if (!result.HasValue) continue;
                any = true;
                if (!result.Value) return false;
            }
            return any ? true : null;
        });
    }

    private static Func<ApplicationUninstallerEntry, bool?> CompileCondition(FilterCondition condition)
    {
        var targets = string.IsNullOrEmpty(condition.TargetPropertyId)
            ? ComparisonTargetInfo.ComparisonTargets.Where(x => x.PossibleStrings == null).ToArray()
            : ComparisonTargetInfo.ComparisonTargets.Where(x => x.Id.Equals(condition.TargetPropertyId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (targets.Length == 0) throw new InvalidDataException(AppLocalization.Text("ListUnknownField") + condition.TargetPropertyId);
        var text = condition.FilterText;
        var words = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var regex = condition.ComparisonMethod == ComparisonMethod.Regex
            ? new Regex(text, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) : null;
        return entry =>
        {
            var sawValue = false;
            foreach (var target in targets)
            {
                var value = target.Getter(entry);
                if (string.IsNullOrEmpty(value)) continue;
                sawValue = true;
                var match = condition.ComparisonMethod switch
                {
                    ComparisonMethod.Equals => value.Equals(text, StringComparison.InvariantCultureIgnoreCase),
                    ComparisonMethod.Any => words.Any(w => value.Contains(w, StringComparison.InvariantCultureIgnoreCase)),
                    ComparisonMethod.Contains => value.Contains(text, StringComparison.InvariantCultureIgnoreCase),
                    ComparisonMethod.StartsWith => value.StartsWith(text, StringComparison.InvariantCultureIgnoreCase),
                    ComparisonMethod.EndsWith => value.EndsWith(text, StringComparison.InvariantCultureIgnoreCase),
                    ComparisonMethod.Regex => regex.IsMatch(value),
                    _ => throw new InvalidDataException(AppLocalization.Text("ListUnknownComparison"))
                };
                if (match) return !condition.InvertResults;
            }
            return sawValue ? condition.InvertResults : null;
        };
    }
}
