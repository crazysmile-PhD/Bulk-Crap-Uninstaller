using System;
using System.Collections.Generic;
using System.Linq;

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
                progressCallback?.Invoke(new ListGenerationProgress(progress++, newResults.Count, entry.DisplayName));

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
            var previousId = recordNoteTransfer == null ? null : target.GetCacheId();
            var sourceId = recordNoteTransfer == null ? null : source.GetCacheId();
            var confirmed = recordNoteTransfer != null &&
                (target.BundleProviderKey != Guid.Empty && target.BundleProviderKey == source.BundleProviderKey ||
                 !string.IsNullOrWhiteSpace(target.DiscoveryCommand) && target.DiscoveryCommand == source.DiscoveryCommand);
            var previousFallback = confirmed ? target.FallbackId : null;
            if (Longer(source.RawDisplayName, target.RawDisplayName)) target.RawDisplayName = source.RawDisplayName;
            else if (target.DisplayName.Length == 0) target.DisplayName = source.DisplayName;
            if (Longer(source.Comment, target.Comment)) target.Comment = source.Comment;
            if (Longer(source.Publisher, target.Publisher)) target.Publisher = source.Publisher;
            if (Longer(source.DisplayVersion, target.DisplayVersion)) target.DisplayVersion = source.DisplayVersion;
            if (string.IsNullOrEmpty(target.FactoryNote)) target.CustomNote = source.FactoryNote;
            target.WebsiteText ??= source.WebsiteText;
            target.IconBitmap ??= source.IconBitmap;
            target.SortedExecutables ??= source.SortedExecutables;
            if (target.DisplayIcon == null && source.DisplayIcon != null) target.DisplayIcon = source.DisplayIcon;
            if (target.EstimatedSize == default) target.EstimatedSize = source.EstimatedSize;
            if (target.InstallDate == default) target.InstallDate = source.InstallDate;
            if (target.Is64Bit == default) target.Is64Bit = source.Is64Bit;

            if (source.InstallLocation != null && (string.IsNullOrEmpty(target.InstallLocation) ||
                !target.IsRegistered && Longer(source.InstallLocation, target.InstallLocation)))
            {
                if (source.ConfirmedInstallLocation == null || (source.IsOrphaned && target.IsRegistered))
                    target.InferInstallLocation(source.InstallLocation, source.LocationFromCommand);
                else target.InstallLocation = source.InstallLocation;
            }
            if (target.InstallSource == null && source.InstallSource != null) target.InstallSource = source.InstallSource;
            target.RatingId ??= source.RatingId;
            if (target.RegistryPath == null && source.RegistryPath != null)
            {
                target.RegistryPath = source.RegistryPath;
                target.Registration = source.Registration;
                target.RegistryKeyName = source.RegistryKeyName;
                target.ParentKeyName = source.ParentKeyName;
                target.IsRegistered = source.IsRegistered;
            }
            target.IsProtected |= source.IsProtected;
            target.SystemComponent |= source.SystemComponent;

            if ((string.IsNullOrWhiteSpace(target.DiscoveryCommand) || target.UninstallerKind == UninstallerType.SimpleDelete) &&
                !string.IsNullOrWhiteSpace(source.DiscoveryCommand) && source.UninstallerKind != UninstallerType.SimpleDelete)
            {
                target.CopyCommandsFrom(source);
                target.ModifyPath = source.ModifyPath;
                target.BundleProviderKey = source.BundleProviderKey;
            }
            else if (string.IsNullOrWhiteSpace(target.DiscoveryCommand) && string.IsNullOrWhiteSpace(source.DiscoveryCommand))
            {
                if (target.UninstallerKind == UninstallerType.Unknown) target.UninstallerKind = source.UninstallerKind;
                if (target.BundleProviderKey == Guid.Empty) target.BundleProviderKey = source.BundleProviderKey;
            }


            if (recordNoteTransfer == null) return;
            var finalId = target.GetCacheId();
            // Either name can survive a confirmed match. Keep the fallback that disappeared.
            if (confirmed)
            {
                if (previousId != null && previousId != finalId && previousId == previousFallback)
                    target.MergedNoteId = previousId;
                else if (sourceId != null && sourceId != finalId && sourceId == source.FallbackId)
                    target.MergedNoteId = sourceId;
            }
            if (previousId != finalId && previousId != sourceId) recordNoteTransfer(previousId, finalId);
            if (sourceId != finalId) recordNoteTransfer(sourceId, finalId);
        }

        private static bool Longer(string? value, string? current) =>
            value != null && (current == null || value.Length > current.Length);
    }
}
