/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UninstallTools.Factory.InfoAdders;

namespace UninstallTools.Factory
{
    internal sealed class FactoryThreadedHelpers
    {
        private readonly PhysicalDriveMap _drives = new();

        public IList<ApplicationUninstallerEntry> DriveApplicationScan(
            ListGenerationProgress.ListGenerationCallback progressCallback,
            List<string> dirsToSkip,
            List<DirectoryInfo> itemsToScan, Action<string?, string?>? recordNoteTransfer)
        {
            var dividedItems = _drives.Group(itemsToScan, directory => directory.Root.Name);

            void ScanDirectory(DirectoryInfo directory, List<ApplicationUninstallerEntry> entries)
            {
                if (UninstallToolsGlobalConfig.IsSystemDirectory(directory) ||
                    directory.Name.StartsWith("Windows", StringComparison.InvariantCultureIgnoreCase))
                    return;

                var detectedEntries = DirectoryFactory.TryCreateFromDirectory(directory, dirsToSkip).ToList();
                ApplicationEntryMerger.MergeResults(entries, detectedEntries, null, recordNoteTransfer);
            }

            var workers = ThreadedWorkSpreader.Run(dividedItems, count => new List<ApplicationUninstallerEntry>(count),
                directory => directory.FullName, ScanDirectory, progressCallback);

            var results = new List<ApplicationUninstallerEntry>();

            foreach (var workerResults in workers)
                ApplicationEntryMerger.MergeResults(results, workerResults, null, recordNoteTransfer);

            return results;
        }

        public void GenerateMissingInformation(IList<ApplicationUninstallerEntry> entries,
            InfoAdderManager infoAdder, IList<Guid>? msiProducts, bool skipRunLast,
            ListGenerationProgress.ListGenerationCallback progressCallback)
        {
            void Enrich(ApplicationUninstallerEntry entry, object? _)
            {
                infoAdder.AddMissingInformation(entry, skipRunLast);
                if (msiProducts != null)
                    entry.IsValid = FactoryTools.CheckIsValid(entry, msiProducts);
            }

            var systemRoot = new DirectoryInfo(Environment.SystemDirectory).Root.Name;
            var dividedItems = _drives.Group(entries, entry =>
            {
                var loc = entry.InstallLocation ?? entry.UninstallerLocation;
                if (!string.IsNullOrEmpty(loc))
                {
                    try
                    {
                        return new DirectoryInfo(loc).Root.Name;
                    }
                    catch (SystemException ex)
                    {
                        Trace.WriteLine(ex);
                    }
                }
                return systemRoot;
            });

            ThreadedWorkSpreader.Run<ApplicationUninstallerEntry, object?>(dividedItems, _ => null,
                entry => entry.DisplayName ?? entry.RatingId ?? string.Empty, Enrich, progressCallback);
        }
    }
}
