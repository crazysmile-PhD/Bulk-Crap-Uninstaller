/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk.Confidence
{
    public static class ConfidenceGenerators
    {
        internal static IEnumerable<ConfidenceRecord> GenerateConfidence(string itemName, int similarityToEntry, string? itemParentPath, int level,
            ApplicationUninstallerEntry applicationUninstallerEntry)
        {
            if (similarityToEntry < 0)
                yield break;

            yield return similarityToEntry == 0
                ? ConfidenceRecords.ProductNamePerfectMatch
                : ConfidenceRecords.ProductNameDodgyMatch;

            yield return new ConfidenceRecord(2 - Math.Abs(level) * 2);

            if (ItemNameEqualsCompanyName(applicationUninstallerEntry, itemName))
                yield return ConfidenceRecords.ItemNameEqualsCompanyName;

            if (level > 0 && !string.IsNullOrWhiteSpace(itemParentPath))
            {
                var company = Path.GetFileName(Path.TrimEndingDirectorySeparator(itemParentPath)).Replace('_', ' ').Trim();
                if (company.Length != 0 && applicationUninstallerEntry.PublisherTrimmed.Contains(company, StringComparison.OrdinalIgnoreCase))
                    yield return ConfidenceRecords.CompanyNameMatch;
            }

            if (UninstallToolsGlobalConfig.IsKnownFolder(itemParentPath))
                yield return ConfidenceRecords.DirectlyInsideKnownFolder;
        }

        private static bool ItemNameEqualsCompanyName(ApplicationUninstallerEntry entry, string itemName)
        {
            var publisher = entry.PublisherTrimmed;
            return !publisher.Equals(entry.DisplayNameTrimmed, StringComparison.OrdinalIgnoreCase) &&
                   publisher.Contains(itemName, StringComparison.OrdinalIgnoreCase);
        }

        internal static void TestForSimilarNames(ApplicationUninstallerEntry target,
            IEnumerable<ApplicationUninstallerEntry> inventory,
            ICollection<KeyValuePair<JunkResultBase, string>> candidates)
        {
            foreach (var (item, name) in candidates)
            {
                var normalized = name.Replace('_', ' ');
                if (inventory.Any(other => other != target &&
                    other.DisplayNameTrimmed.Contains(normalized, StringComparison.OrdinalIgnoreCase)))
                    item.Confidence.Add(ConfidenceRecords.UsedBySimilarNamedApp);
            }
        }
    }
}
