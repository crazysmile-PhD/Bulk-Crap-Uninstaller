/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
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

        internal static void CopyMissingInformation(ApplicationUninstallerEntry target, ApplicationUninstallerEntry source,
            Action<string?, string?>? recordNoteTransfer = null)
        {
            // Prefer richer descriptions, never a longer command or registry key.
            if (Longer(source.RawDisplayName, target.RawDisplayName)) target.RawDisplayName = source.RawDisplayName;
            else if (target.DisplayName.Length == 0) target.DisplayName = source.DisplayName;
            if (Longer(source.Comment, target.Comment)) target.Comment = source.Comment;
            if (Longer(source.Publisher, target.Publisher)) target.Publisher = source.Publisher;
            if (Longer(source.DisplayVersion, target.DisplayVersion)) target.DisplayVersion = source.DisplayVersion;
            if (string.IsNullOrEmpty(target.CustomNote)) target.CustomNote = source.CustomNote;
            target.AboutUrl ??= source.AboutUrl;
            target.IconBitmap ??= source.IconBitmap;
            target.SortedExecutables ??= source.SortedExecutables;
            if (target.DisplayIcon == null && source.DisplayIcon != null) target.DisplayIcon = source.DisplayIcon;
            if (target.EstimatedSize == default) target.EstimatedSize = source.EstimatedSize;
            if (target.InstallDate == default) target.InstallDate = source.InstallDate;
            if (target.Is64Bit == default) target.Is64Bit = source.Is64Bit;
            if (source.StartupEntries != null)
                target.StartupEntries = target.StartupEntries?.Concat(source.StartupEntries) ?? source.StartupEntries;

            if (source.InstallLocation != null && (string.IsNullOrEmpty(target.InstallLocation) ||
                !target.IsRegistered && Longer(source.InstallLocation, target.InstallLocation)))
                target.InstallLocation = source.InstallLocation;
            if (target.InstallSource == null && source.InstallSource != null) target.InstallSource = source.InstallSource;
            target.RatingId ??= source.RatingId;
            if (target.RegistryPath == null && source.RegistryPath != null)
            {
                target.RegistryPath = source.RegistryPath;
                target.RegistryKeyName = source.RegistryKeyName;
                target.ParentKeyName = source.ParentKeyName;
                target.IsRegistered = source.IsRegistered;
            }
            target.IsProtected |= source.IsProtected;
            target.SystemComponent |= source.SystemComponent;

            // Adopt all command fields together. Never leave an unrelated quiet command behind.
            if ((!target.UninstallPossible || target.UninstallerKind == UninstallerType.SimpleDelete) &&
                source.UninstallPossible && source.UninstallerKind != UninstallerType.SimpleDelete)
            {
                target.UninstallerKind = source.UninstallerKind;
                target.UninstallString = source.UninstallString;
                target.QuietUninstallString = source.QuietUninstallString;
                target.UninstallerFullFilename = source.UninstallerFullFilename;
                target.UninstallerLocation = source.UninstallerLocation;
                target.ModifyPath = source.ModifyPath;
                target.BundleProviderKey = source.BundleProviderKey;
            }
            else if (!target.UninstallPossible && !source.UninstallPossible)
            {
                if (target.UninstallerKind == UninstallerType.Unknown) target.UninstallerKind = source.UninstallerKind;
                if (target.BundleProviderKey == Guid.Empty) target.BundleProviderKey = source.BundleProviderKey;
            }

            foreach (var item in source.AdditionalJunk)
                target.AdditionalJunk.Add(item is JunkResultBase junk ? junk.ForApplication(target) : item);

            // Cache IDs can depend on both name and path. Transfer only to the finished entry.
            recordNoteTransfer?.Invoke(source.GetCacheId(), target.GetCacheId());
        }

        private static bool Longer(string? value, string? current) =>
            value != null && (current == null || value.Length > current.Length);
    }
}
