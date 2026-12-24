/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
using Klocman.Tools;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Factory
{
    internal static class ApplicationEntryMerger
    {
#nullable enable
        internal static void MergeResults(ICollection<ApplicationUninstallerEntry> baseEntries,
            ICollection<ApplicationUninstallerEntry> newResults, ListGenerationProgress.ListGenerationCallback? progressCallback,
            Action<string?, string?>? recordNoteTransfer = null)
        {
            if (newResults.Count == 0) return;
            var index = new EntryMatchIndex(baseEntries, newResults.Any(entry => entry.IsOrphaned));
            var newToAdd = new List<ApplicationUninstallerEntry>();
            var progress = 0;

            foreach (var entry in newResults)
            {
                progressCallback?.Invoke(new ListGenerationProgress(progress++, newResults.Count, null));

                var match = index.Find(entry);
                if (match >= 0)
                {
                    var matchedEntry = index[match];
                    if (matchedEntry.UninstallPossible)
                        entry.UninstallerKind = UninstallerType.Unknown;

                    index.Update(match, false);
                    CopyMissingInformation(matchedEntry, entry, recordNoteTransfer);
                    index.Update(match, true);
                    continue;
                }

                newToAdd.Add(entry);
            }

            foreach (var newEntry in newToAdd)
                baseEntries.Add(newEntry);
        }
#nullable restore

#nullable enable annotations
        internal static void CopyMissingInformation(ApplicationUninstallerEntry baseEntry, ApplicationUninstallerEntry entryToMerge,
            Action<string?, string?>? recordNoteTransfer = null, bool copyNoteValue = true)
#nullable restore annotations
        {
            if (baseEntry.StartupEntries != null && entryToMerge.StartupEntries != null)
                baseEntry.StartupEntries = baseEntry.StartupEntries.Concat(entryToMerge.StartupEntries);

            void CopyPropertyIfBetter(CompiledPropertyInfo<ApplicationUninstallerEntry> property, bool alwaysCopy)
            {
                var newValue = property.CompiledGet(entryToMerge);
                if (Equals(newValue, property.Tag)) return;

                if (alwaysCopy)
                {
                    property.CompiledSet(baseEntry, newValue);
                }
                else
                {
                    var oldValue = property.CompiledGet(baseEntry);
                    if (Equals(oldValue, property.Tag) ||
                        newValue is string sNew && oldValue is string sOld && sNew.Length > sOld.Length)
                        property.CompiledSet(baseEntry, newValue);
                }
            }

            foreach (var property in ApplicationEntryPropertyMetadata.OtherProperties)
            {

                if (property.PropertyInfo.Name == nameof(ApplicationUninstallerEntry.CustomNote))
                {
                    recordNoteTransfer?.Invoke(entryToMerge.GetCacheId(), baseEntry.GetCacheId());
                    if (!copyNoteValue) continue;
                }
                CopyPropertyIfBetter(property, false);
            }


            if (baseEntry.UninstallerKind == UninstallerType.Unknown && entryToMerge.UninstallerKind != UninstallerType.Unknown ||
                baseEntry.UninstallerKind == UninstallerType.SimpleDelete && entryToMerge.UninstallPossible ||
                !baseEntry.UninstallPossible ||
                entryToMerge.UninstallerKind == UninstallerType.PowerShell)
            {
                baseEntry.UninstallerKind = entryToMerge.UninstallerKind;
                foreach (var property in ApplicationEntryPropertyMetadata.UninstallerProperties)
                    CopyPropertyIfBetter(property, true);
            }

            foreach (var item in entryToMerge.AdditionalJunk)
                baseEntry.AdditionalJunk.Add(item is JunkResultBase junk ? junk.ForApplication(baseEntry) : item);
        }
    }
}
