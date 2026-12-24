/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Properties;
using UninstallTools.Uninstaller;

namespace UninstallTools.Junk
{
    public static class JunkManager
    {
        /// <summary>Keep installed applications as context when scanning a completed uninstall task.</summary>
        public static List<ApplicationUninstallerEntry> GetUninstallScanContext(
            IEnumerable<ApplicationUninstallerEntry> allUninstallers,
            IEnumerable<BulkUninstallEntry> taskEntries, bool simulate)
            => GetUninstallScanContext(allUninstallers, taskEntries, simulate, RegistryKeyDefinitelyMissing);

        internal static List<ApplicationUninstallerEntry> GetUninstallScanContext(
            IEnumerable<ApplicationUninstallerEntry> allUninstallers,
            IEnumerable<BulkUninstallEntry> taskEntries, bool simulate,
            Func<ApplicationUninstallerEntry, bool> registryKeyDefinitelyMissing)
        {
            if (allUninstallers == null) throw new ArgumentNullException(nameof(allUninstallers));
            if (taskEntries == null) throw new ArgumentNullException(nameof(taskEntries));
            if (registryKeyDefinitelyMissing == null) throw new ArgumentNullException(nameof(registryKeyDefinitelyMissing));

            var inventory = allUninstallers.ToList();
            if (simulate) return inventory;

            var removed = new HashSet<ApplicationUninstallerEntry>();
            foreach (var taskEntry in taskEntries)
            {
                var app = taskEntry.UninstallerEntry;
                if (taskEntry.CurrentStatus != UninstallStatus.Completed || !taskEntry.Finished || taskEntry.IsRunning || !app.IsRegistered ||
                    string.IsNullOrWhiteSpace(app.RegistryPath) ||
                    app.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus)
                    continue;
                try
                {
                    if (registryKeyDefinitelyMissing(app)) removed.Add(app);
                }
                catch (SystemException)
                {
                    // Inaccessible or invalid keys are not evidence that an app is gone.
                }
            }
            return inventory.Where(app => !removed.Contains(app)).ToList();
        }

        private static bool RegistryKeyDefinitelyMissing(ApplicationUninstallerEntry app)
        {
            using var key = app.OpenRegKey();
            return key == null;
        }

        private static IEnumerable<IJunkResult> CleanUpResults(IEnumerable<IJunkResult> input,
            IEnumerable<ApplicationUninstallerEntry> inventory, IEnumerable<string> programRoots = null)
        {
            var prohibitedLocations = GetProhibitedLocations(programRoots);
            var ownership = new CleanupOwnership(inventory);
            return RemoveDuplicates(input)
                .Where(x => JunkDoesNotPointToDirectories(x, prohibitedLocations))
                .Where(JunkDoesNotPointToSelf)
                .Where(ownership.CanRemove);
        }




        private static bool JunkDoesNotPointToSelf(IJunkResult x)
        {
            if (x is FileSystemJunk fileSystemJunk)
            {
                return fileSystemJunk.Path == null || 
                       !PathTools.IsFilesystemPathInsideBasePath(UninstallToolsGlobalConfig.AppLocation, fileSystemJunk.Path.FullName, true);
            }

            if (x is StartupJunkNode startupJunk)
            {
                return startupJunk.Entry?.CommandFilePath == null || 
                       !PathTools.IsFilesystemPathInsideBasePath(UninstallToolsGlobalConfig.AppLocation, startupJunk.Entry.CommandFilePath, true);
            }

            return true;
        }




        private static IEnumerable<IJunkResult> RemoveDuplicates(IEnumerable<IJunkResult> input)
        {
            // Display labels can coincide for different values, especially decoded UserAssist names.
            static string Identity(IJunkResult item) => item switch
            {
                RegistryValueJunk value => "value\0" + value.FullRegKeyPath + '\0' + value.ValueName,
                RegistryKeyJunk key => "key\0" + key.FullRegKeyPath,
                FileSystemJunk file => "path\0" + Path.TrimEndingDirectorySeparator(file.ReviewedPath),
                _ => item.GetType().FullName + '\0' + item.GetDisplayName()
            };

            foreach (var appGroup in input.GroupBy(x => x.Application))
            {
                foreach (var group in appGroup.GroupBy(Identity, StringComparer.OrdinalIgnoreCase))
                {
                    IJunkResult firstJunkResult = null;
                    foreach (var junkResult in group)
                    {
                        if (firstJunkResult == null)
                            firstJunkResult = junkResult;
                        else
                            firstJunkResult.Confidence.AddRange(junkResult.Confidence.ConfidenceParts);
                    }

                    if (firstJunkResult != null)
                        yield return firstJunkResult;
                }
            }
        }

        private static bool JunkDoesNotPointToDirectories(IJunkResult arg, HashSet<string> prohibitedDirs)
        {
            if (arg is not FileSystemJunk fileSystemJunk)
                return true;

            return !prohibitedDirs.Contains(Path.TrimEndingDirectorySeparator(fileSystemJunk.ReviewedPath));
        }




        private static HashSet<string> GetProhibitedLocations(IEnumerable<string> programRoots)
        {
            var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddRange(IEnumerable<string> paths)
            {
                foreach (var path in paths
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Attempt(System.IO.Path.GetFullPath)
                    .Select(Path.TrimEndingDirectorySeparator))
                {
                    // Removing an ancestor also removes the protected directory.
                    for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
                        if (!results.Add(current)) break;
                }
            }

            AddRange(UninstallToolsGlobalConfig.KnownFolderList);
            AddRange(Enum.GetValues<Klocman.Native.CSIDL>().Attempt(WindowsTools.GetEnvironmentPath));
            if (programRoots != null) AddRange(programRoots);

            var knownFolderstype = Type.GetType("Windows.Storage.KnownFolders, Microsoft.Windows.SDK.NET", false);

            if (knownFolderstype != null)
            {
                try
                {
                    AddRange(knownFolderstype.GetProperties().Attempt(p => ((Windows.Storage.StorageFolder)p.GetValue(null))!.Path));
                }
                catch (Exception ex)
                {
                    Trace.WriteLine("Failed to collect KnownFolders: " + ex);
                }
            }

            return results;
        }

        public static IEnumerable<IJunkResult> FindJunk(IEnumerable<ApplicationUninstallerEntry> targets,
            ICollection<ApplicationUninstallerEntry> allUninstallers, ListGenerationProgress.ListGenerationCallback progressCallback,
            IReadOnlyCollection<string> programFileRoots, Action<Exception> reportError)
            => FindJunk(targets, allUninstallers, progressCallback, CreateDefaultJunkScanners(programFileRoots), reportError, programFileRoots);


        public static IEnumerable<IJunkCreator> CreateDefaultJunkScanners(IReadOnlyCollection<string> programFileRoots)
        {
            if (programFileRoots == null) throw new ArgumentNullException(nameof(programFileRoots));
            var roots = programFileRoots.ToArray();
            var searchRoots = UninstallToolsGlobalConfig.JunkSearchDirs.Concat(roots).ToArray();
            Func<IJunkCreator>[] creators =
            {
                () => new AppCompatFlagScanner(),
                () => new AudioPolicyConfigScanner(),
                () => new ComScanner(),
                () => new DebugTracingScanner(),
                () => new EventLogScanner(),
                () => new FirewallRuleScanner(),
                () => new HeapLeakDetectionScanner(),
                () => new InstallerFoldersScanner(),
                () => new RegisteredApplicationsFinder(),
                () => SoftwareRegKeyScanner.ForProgramRoots(roots),
                () => new TracingScanner(),
                () => new UninstallerKeySearcher(),
                () => new UserAssistScanner(),
                () => new ShortcutJunk(),
                () => new StartupJunk(),
                () => new CommonDriveJunkScanner(searchRoots),
                () => new InstallLocationScanner(roots),
                () => new PrefetchScanner(),
                () => new SpecificUninstallerKindScanner(),
                () => new UninstallerLocationScanner(roots),
                () => new WerScanner(),
                () => new SteamFactory()
            };
            // A scanner that failed to start must not silently disappear from a cleanup scan.
            return creators.Select(create => create());
        }


        public static IEnumerable<IJunkResult> FindJunk(IEnumerable<ApplicationUninstallerEntry> targets,
            ICollection<ApplicationUninstallerEntry> allUninstallers, ListGenerationProgress.ListGenerationCallback progressCallback,
            IEnumerable<IJunkCreator> junkScanners, Action<Exception> reportError)
            => FindJunk(targets, allUninstallers, progressCallback, junkScanners, reportError, null);

        internal static IEnumerable<IJunkResult> FindJunk(IEnumerable<ApplicationUninstallerEntry> targets,
            ICollection<ApplicationUninstallerEntry> allUninstallers, ListGenerationProgress.ListGenerationCallback progressCallback,
            IEnumerable<IJunkCreator> junkScanners, Action<Exception> reportError, IEnumerable<string> programRoots)
        {
            if (progressCallback == null) throw new ArgumentNullException(nameof(progressCallback));
            if (junkScanners == null) throw new ArgumentNullException(nameof(junkScanners));
            if (reportError == null) throw new ArgumentNullException(nameof(reportError));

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
            var targetEntries = targets as IList<ApplicationUninstallerEntry> ?? targets.ToList();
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

            foreach (var target in targetEntries)
                results.AddRange(target.AdditionalJunk);

            return CleanUpResults(results, allUninstallers, programRoots);
        }

        public static IEnumerable<IJunkResult> FindProgramFilesJunk(
            ICollection<ApplicationUninstallerEntry> allUninstallers, IEnumerable<string> customProgramFiles)
            => FindProgramFilesJunk(allUninstallers, customProgramFiles, null);

        public static IEnumerable<IJunkResult> FindProgramFilesJunk(
            ICollection<ApplicationUninstallerEntry> allUninstallers, IEnumerable<string> customProgramFiles,
            Action<Exception> reportError)
        {
            var roots = customProgramFiles.ToArray();
            var pfScanner = new ProgramFilesOrphans(roots, reportError);
            pfScanner.Setup(allUninstallers);
            return CleanUpResults(pfScanner.FindAllJunk().ToList(), allUninstallers, roots);
        }
    }
}
