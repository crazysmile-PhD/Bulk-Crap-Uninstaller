using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Properties;
using UninstallTools.Uninstaller;

namespace UninstallTools.Junk
{
    public enum JunkSearchMode { Targeted, IncludeRegistryNames, Extended, Deep }

    public static class JunkManager
    {
        public static bool CanReviewCompleted(BulkUninstallEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            if (entry.IsRunning || !entry.Finished || entry.CurrentStatus != UninstallStatus.Completed) return false;
            var app = entry.UninstallerEntry;
            return !app.IsProtected && app.Package == null &&
                   app.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus) &&
                   (!app.IsRegistered || app.IsRegistryKeyDefinitelyMissing());
        }

        public static bool RequiresVendorConfirmation(BulkUninstallEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            return !entry.IsRunning && !entry.UninstallerEntry.IsProtected &&
                entry.UninstallerEntry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus &&
                entry.CurrentStatus is UninstallStatus.Unconfirmed or UninstallStatus.Completed;
        }

        private static IEnumerable<IJunkResult> CleanUpResults(IEnumerable<IJunkResult> input,
            IEnumerable<ApplicationUninstallerEntry> inventory, IEnumerable<string> programRoots)
        {
            var policy = new RemovalPolicy(inventory, programRoots);
            return RemoveDuplicates(input.Where(policy.Allows));
        }

        private static IEnumerable<IJunkResult> RemoveDuplicates(IEnumerable<IJunkResult> input)
        {
            static string Identity(IJunkResult item) => item switch
            {
                RegistryValueJunk value => "value\0" + value.FullRegKeyPath + '\0' + value.ValueName,
                RegistryKeyJunk key => "key\0" + key.FullRegKeyPath,
                FileSystemJunk file => "path\0" + Path.TrimEndingDirectorySeparator(file.ReviewedPath),
                _ => item.GetType().FullName + '\0' + item.GetDisplayName()
            };

            foreach (var appGroup in input.GroupBy(x => x.Application))
            {
                var byIdentity = new Dictionary<string, IJunkResult>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in appGroup)
                {
                    var id = Identity(item);
                    if (!byIdentity.TryGetValue(id, out var first))
                    {
                        byIdentity.Add(id, item);
                        continue;
                    }
                    // A second, name-based hint is not evidence against a verified match.
                    // Preserve the scanner that can revalidate the direct result at deletion.
                    if (IsNameHint(item) && first.Confidence.HasDirectEvidence) continue;
                    if (IsNameHint(first) && item.Confidence.HasDirectEvidence) byIdentity[id] = item;
                    else first.Confidence.AddRange(item.Confidence.ConfidenceParts);
                }
                foreach (var item in byIdentity.Values) yield return item;
            }
        }

        public static IEnumerable<IJunkResult> FindJunk(IEnumerable<ApplicationUninstallerEntry> targets,
            ICollection<ApplicationUninstallerEntry> allUninstallers, ListGenerationProgress.ListGenerationCallback progressCallback,
            IReadOnlyCollection<string> programFileRoots, Action<Exception> reportError, JunkSearchMode mode = JunkSearchMode.Targeted,
            bool includeProfileData = false)
        {
            var batch = targets as IReadOnlyCollection<ApplicationUninstallerEntry> ?? targets.ToArray();
            var scanners = mode == JunkSearchMode.Extended
                ? CreateExtendedJunkScanners(programFileRoots)
                : CreateDefaultJunkScanners(programFileRoots);
            if (mode == JunkSearchMode.Deep)
            {
                scanners = scanners.Prepend(new OwnedRegistry(batch)).Append(new ApplicationDataHints(batch, UninstallToolsGlobalConfig.JunkSearchDirs)
                {
                    IncludeProfileData = includeProfileData
                });
                if (batch.Any(app => app.ConfirmedInstallLocation != null && !app.IsProtected && app.Package == null))
                    scanners = scanners.Append(new ShortcutJunk())
                        .Append(new FileRegistrationScanner(SoftwareRegKeyScanner.KeyLm, SoftwareRegKeyScanner.KeyCu)
                        {
                            SkipInaccessibleRecords = true
                        });
            }
            if (mode is JunkSearchMode.IncludeRegistryNames or JunkSearchMode.Deep)
                scanners = scanners.Append(new RegistryNameHints(batch, SoftwareRegKeyScanner.DefaultRoots().ToArray())
                {
                    IncludeRelatedKeys = mode == JunkSearchMode.Deep
                });

            return ScanWith(batch, allUninstallers, progressCallback, scanners, reportError, programFileRoots)
                .Where(item => mode is JunkSearchMode.Deep or JunkSearchMode.Extended || IsTargetedResult(item));
        }

        internal static bool IsTargetedResult(IJunkResult item) =>
            item.Confidence.HasDirectEvidence || IsNameHint(item);

        internal static bool IsNameHint(IJunkResult item) =>
            item.Source is RegistryNameHints or RegistryReviewHint or ApplicationDataHints or CommonDriveJunkScanner;


        public static IEnumerable<IJunkCreator> CreateDefaultJunkScanners(IReadOnlyCollection<string> programFileRoots)
        {
            ArgumentNullException.ThrowIfNull(programFileRoots);
            return
            [
                new InstallLocationScanner(programFileRoots), new StartupJunk(),
                new UninstallerKeySearcher(), new TargetedReferences(), new SteamFactory()
            ];
        }

        internal static IEnumerable<IJunkCreator> CreateExtendedJunkScanners(IReadOnlyCollection<string> programFileRoots)
        {
            ArgumentNullException.ThrowIfNull(programFileRoots);
            var roots = programFileRoots.ToArray();
            var searchRoots = UninstallToolsGlobalConfig.JunkSearchDirs.Concat(roots).ToArray();

            return
            [
                new FileRegistrationScanner(SoftwareRegKeyScanner.KeyLm, SoftwareRegKeyScanner.KeyCu),
                SoftwareRegKeyScanner.ForProgramRoots(roots),
                new UninstallerKeySearcher(),
                new ShortcutJunk(),
                new StartupJunk(),
                new CommonDriveJunkScanner(searchRoots),
                new InstallLocationScanner(roots),
                new SteamFactory()
            ];
        }


        internal static IEnumerable<IJunkResult> ScanWith(IEnumerable<ApplicationUninstallerEntry> targets,
            ICollection<ApplicationUninstallerEntry> allUninstallers, ListGenerationProgress.ListGenerationCallback progressCallback,
            IEnumerable<IJunkCreator> junkScanners, Action<Exception> reportError, IEnumerable<string>? programRoots = null)
        {
            ArgumentNullException.ThrowIfNull(progressCallback);
            ArgumentNullException.ThrowIfNull(junkScanners);
            ArgumentNullException.ThrowIfNull(reportError);

            var targetEntries = targets as ICollection<ApplicationUninstallerEntry> ?? targets.ToArray();
            var scannerProgress = new ListGenerationProgress(-1, 0, Localisation.Junk_Progress_Startup);
            progressCallback(scannerProgress);
            var timer = Stopwatch.StartNew();
            void ReportPath(string path)
            {
                if (timer.ElapsedMilliseconds < 100) return;
                timer.Restart();
                var entry = scannerProgress.Inner;
                progressCallback(new ListGenerationProgress(scannerProgress.CurrentCount,
                    scannerProgress.TotalCount, scannerProgress.Message)
                {
                    Inner = new ListGenerationProgress(entry?.CurrentCount ?? 0, entry?.TotalCount ?? -1, path)
                });
            }

            var scanners = new List<IJunkCreator>();
            foreach (var junkCreator in junkScanners)
            {
                try
                {
                    if (junkCreator is IReportingJunkCreator reporting)
                        reporting.Setup(allUninstallers, reportError, ReportPath);
                    else junkCreator.Setup(allUninstallers);
                    scanners.Add(junkCreator);
                }
                catch (SystemException ex) when (ex is not OperationCanceledException) { reportError(ex); }
            }

            var results = new List<IJunkResult>();
            var progress = 0;
            foreach (var junkCreator in scanners)
            {
                scannerProgress = new ListGenerationProgress(progress++, scanners.Count, junkCreator.CategoryName);

                var entryProgress = 0;
                foreach (var target in targetEntries)
                {
                    scannerProgress.Inner = new ListGenerationProgress(entryProgress++, targetEntries.Count, target.DisplayName);
                    progressCallback(scannerProgress);

                    try { results.AddRange(junkCreator.FindJunk(target)); }
                    catch (SystemException ex) when (ex is not OperationCanceledException) { reportError(ex); }
                }
            }

            progressCallback(new ListGenerationProgress(-1, 0, Localisation.Junk_Progress_Finishing));

            return CleanUpResults(results, allUninstallers, programRoots ?? []);
        }

        public static IEnumerable<IJunkResult> FindProgramFilesJunk(
            ICollection<ApplicationUninstallerEntry> allUninstallers, IEnumerable<string> customProgramFiles,
            Action<Exception> reportError, Action<DirectoryInfo> beforeRead)
        {
            ArgumentNullException.ThrowIfNull(allUninstallers);
            ArgumentNullException.ThrowIfNull(customProgramFiles);
            var roots = customProgramFiles.ToArray();
            var pfScanner = new ProgramFilesOrphans(roots, reportError);
            pfScanner.Setup(allUninstallers);
            return CleanUpResults(pfScanner.FindAllJunk(beforeRead), allUninstallers, roots);
        }
    }
}
