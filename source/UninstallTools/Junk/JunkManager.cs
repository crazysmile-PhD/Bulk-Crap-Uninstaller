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
            IEnumerable<ApplicationUninstallerEntry> inventory)
        {
            var prohibitedLocations = GetProhibitedLocations();
            // A negative confidence score alone still permits manual deletion. Cover every
            // directory source, including additional junk supplied by a helper.
            var occupied = inventory.SelectMany(app => new[] { app.InstallLocation, app.UninstallerLocation, app.UninstallerFullFilename }
                .Select(path => (App: app, Path: PathTools.NormalizeFilesystemPathForComparison(path))))
                .Where(item => item.Path != null).ToArray();

            var registrations = inventory.Where(app => !string.IsNullOrWhiteSpace(app.RegistryPath)).ToArray();
            bool CanRemovePath(IJunkResult result)
            {
                // A key may have been claimed by a different product since the original scan.
                if (result is RegistryKeyJunk key)
                    return !registrations.Any(app => app != result.Application &&
                        (PathTools.SubPathIsInsideBasePath(app.RegistryPath, key.FullRegKeyPath, false, true) ||
                         (key is not RegistryValueJunk &&
                          PathTools.SubPathIsInsideBasePath(key.FullRegKeyPath, app.RegistryPath, false, true))));
                if (result is not FileSystemJunk junk) return true;
                if (!junk.CanReview) return false;

                var path = PathTools.NormalizeFilesystemPathForComparison(junk.Path.FullName);
                if (path == null || PathTools.IsFilesystemPathInsideBasePath(junk.Path.FullName, UninstallToolsGlobalConfig.AppLocation, true))
                    return false;

                var target = PathTools.NormalizeFilesystemPathForComparison(result.Application?.InstallLocation);
                foreach (var item in occupied)
                {
                    if (item.App == result.Application) continue;
                    if (PathTools.SubPathIsInsideBasePath(path, item.Path, false, true)) return false;
                    if (!PathTools.SubPathIsInsideBasePath(item.Path, path, false, false)) continue;

                    // A nested installation owns its own tree, not its host's other files.
                    // SteamFactory additionally identifies the game's per-ID cache directories.
                    if (!PathTools.SubPathIsInsideBasePath(item.Path, target, false, false) ||
                        !(result.Source is SteamFactory || PathTools.SubPathIsInsideBasePath(target, path, false, true)))
                        return false;
                }
                return true;
            }

            return RemoveDuplicates(input)
                .Where(x => JunkDoesNotPointToDirectories(x, prohibitedLocations))
                .Where(JunkDoesNotPointToSelf)
                .Where(CanRemovePath);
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

            var scanners = new List<IJunkCreator>();
            foreach (var junkCreator in junkScanners)
            {
                try
                {
                    junkCreator.Setup(allUninstallers);
                    scanners.Add(junkCreator);
                }
                catch (SystemException ex) when (ex is not OperationCanceledException) { reportError(ex); }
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

            return CleanUpResults(results, allUninstallers);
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
            return CleanUpResults(pfScanner.FindAllJunk().ToList(), allUninstallers);
        }
    }
}
