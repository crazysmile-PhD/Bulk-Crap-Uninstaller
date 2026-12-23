/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        private static IEnumerable<IJunkResult> CleanUpResults(IEnumerable<IJunkResult> input)
        {
            var prohibitedLocations = GetProhibitedLocations();

            return RemoveDuplicates(input)
                .Where(x => JunkDoesNotPointToDirectories(x, prohibitedLocations))
                .Where(JunkDoesNotPointToSelf);
        }




        private static bool JunkDoesNotPointToSelf(IJunkResult x)
        {
            if (x is FileSystemJunk fileSystemJunk)
            {
                return fileSystemJunk.Path == null || 
                       !fileSystemJunk.Path.FullName.StartsWith(UninstallToolsGlobalConfig.AppLocation, StringComparison.OrdinalIgnoreCase);
            }

            if (x is StartupJunkNode startupJunk)
            {
                return startupJunk.Entry?.CommandFilePath == null || 
                       !startupJunk.Entry.CommandFilePath.StartsWith(UninstallToolsGlobalConfig.AppLocation, StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }




        private static IEnumerable<IJunkResult> RemoveDuplicates(IEnumerable<IJunkResult> input)
        {
            foreach (var appGroup in input.GroupBy(x => x.Application))
            {
                foreach (var group in appGroup.GroupBy(x => PathTools.NormalizePath(x.GetDisplayName()).ToLowerInvariant()))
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

            return !prohibitedDirs.Contains(fileSystemJunk.Path.FullName.ToLowerInvariant());
        }




        private static HashSet<string> GetProhibitedLocations()
        {
            var results = new HashSet<string>();

            void AddRange(IEnumerable<string> paths)
            {
                foreach (var path in paths
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Attempt(System.IO.Path.GetFullPath)
                    .Select(x => x.ToLowerInvariant()))
                {
                    results.Add(path);
                }
            }

            AddRange(Enum.GetValues<Klocman.Native.CSIDL>().Attempt(WindowsTools.GetEnvironmentPath));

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
            => FindJunk(targets, allUninstallers, progressCallback, CreateDefaultJunkScanners(programFileRoots), reportError);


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
                () => new SoftwareRegKeyScanner(),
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
        {
            if (progressCallback == null) throw new ArgumentNullException(nameof(progressCallback));
            if (junkScanners == null) throw new ArgumentNullException(nameof(junkScanners));
            if (reportError == null) throw new ArgumentNullException(nameof(reportError));

            progressCallback(new ListGenerationProgress(-1, 0, Localisation.Junk_Progress_Startup));

            var scanners = junkScanners.ToList();

            foreach (var junkCreator in scanners)
            {
                junkCreator.Setup(allUninstallers);
            }

            var results = new List<IJunkResult>();
            var targetEntries = targets as IList<ApplicationUninstallerEntry> ?? targets.ToList();
            var progress = 0;
            foreach (var junkCreator in scanners)
            {
                var scannerProgress = new ListGenerationProgress(progress++, scanners.Count, junkCreator.CategoryName);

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

            return CleanUpResults(results);
        }

        public static IEnumerable<IJunkResult> FindProgramFilesJunk(
            ICollection<ApplicationUninstallerEntry> allUninstallers, IEnumerable<string> customProgramFiles)
            => FindProgramFilesJunk(allUninstallers, customProgramFiles, null);

        public static IEnumerable<IJunkResult> FindProgramFilesJunk(
            ICollection<ApplicationUninstallerEntry> allUninstallers, IEnumerable<string> customProgramFiles,
            Action<Exception> reportError)
        {
            var pfScanner = new ProgramFilesOrphans(customProgramFiles, reportError);
            pfScanner.Setup(allUninstallers);
            return CleanUpResults(pfScanner.FindAllJunk().ToList());
        }
    }
}
