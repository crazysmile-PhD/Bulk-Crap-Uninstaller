#nullable enable
using System;
using System.Collections.Generic;
using UninstallTools.Properties;

namespace UninstallTools.Lists
{
    public sealed class Filter : ITestEntry
    {
        public Filter()
        {
        }

        public Filter(string? name, string filterText)
        {
            if (!string.IsNullOrEmpty(name))
                Name = name;

            if (string.IsNullOrEmpty(filterText))
                throw new ArgumentException(Localisation.UninstallListItem_ValueEmpty, nameof(filterText));

            if (filterText.AsSpan().ContainsAny('\n', '\r'))
                throw new ArgumentException(Localisation.UninstallListItem_NewLineInValue, nameof(filterText));

            ComparisonEntries.Add(new FilterCondition { FilterText = filterText });
        }

        public Filter(string? name, bool exclude, params FilterCondition[] conditions)
        {
            if (!string.IsNullOrEmpty(name))
                Name = name;
            Exclude = exclude;
            ComparisonEntries.AddRange(conditions);
        }

        internal static Filter ForApplication(ApplicationUninstallerEntry app, bool exclude)
        {
            var filter = new Filter { Name = app.DisplayName, Exclude = exclude };
            Add(nameof(app.DisplayName), app.DisplayName);
            Add(nameof(app.UninstallerKind), app.UninstallerKind.ToString());
            Add(nameof(app.RegistryPath), app.RegistryPath);
            Add(nameof(app.InstallLocation), app.InstallLocation);
            Add(nameof(app.Publisher), app.Publisher);
            // Different products can share one directory and a common uninstaller.
            if (string.IsNullOrWhiteSpace(app.RegistryPath))
            {
                if (app.BundleProviderKey != Guid.Empty)
                    Add(nameof(app.BundleProviderKey), app.BundleProviderKey.ToString());
                else if (app.UninstallerKind != UninstallerType.SimpleDelete)
                    Add(string.IsNullOrWhiteSpace(app.UninstallString) ? nameof(app.QuietUninstallString) :
                        nameof(app.UninstallString), app.DiscoveryCommand);
            }
            return filter;

            void Add(string id, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    filter.ComparisonEntries.Add(new FilterCondition(value, ComparisonMethod.Equals, id));
            }
        }

        internal bool HasSameConditions(Filter other)
        {
            if (ComparisonEntries.Count != other.ComparisonEntries.Count) return false;
            for (var i = 0; i < ComparisonEntries.Count; i++)
            {
                var left = ComparisonEntries[i];
                var right = other.ComparisonEntries[i];
                if (left.TargetPropertyId != right.TargetPropertyId || left.ComparisonMethod != right.ComparisonMethod ||
                    left.InvertResults != right.InvertResults || left.Enabled != right.Enabled ||
                    !left.EqualValue(right.FilterText)) return false;
            }
            return true;
        }

        public string Name { get; set; } = Localisation.UninstallListEditor_NewFilter;

        public bool Exclude { get; set; }

        internal List<FilterCondition> ComparisonEntries { get; } = [];

        internal bool IsValid
        {
            get
            {
                var active = false;
                foreach (var condition in ComparisonEntries)
                {
                    if (!condition.Enabled) continue;
                    if (!condition.IsValid) return false;
                    active = true;
                }
                return active;
            }
        }

        public bool? TestEntry(ApplicationUninstallerEntry input)
        {
            if (!Enabled || input == null) return null;
            var active = false;
            foreach (var condition in ComparisonEntries)
            {
                if (!condition.Enabled) continue;
                if (condition.TestEntry(input) != true) return false;
                active = true;
            }
            return active ? true : null;
        }

        public bool Enabled { get; set; } = true;

        public override string ToString() => Name;
    }
}
