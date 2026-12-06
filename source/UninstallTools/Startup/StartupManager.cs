using System;
using System.Collections.Generic;
using System.Linq;
using Klocman.Tools;
using Microsoft.Win32.TaskScheduler;
using UninstallTools.Properties;
using UninstallTools.Startup.Browser;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;

namespace UninstallTools.Startup
{
    public static class StartupManager
    {

        public static IReadOnlyList<StartupDiscoverySource> CreateDefaultSources() => new[]
        {
            new StartupDiscoverySource(Localisation.StartupEntries, reportError => StartupEntryFactory.GetStartupItems(reportError)),
            new StartupDiscoverySource(Localisation.Startup_ShortName_Task, _ => TaskEntryFactory.GetTaskStartupEntries()),
            new StartupDiscoverySource(Localisation.Startup_Shortname_BrowserHelper, _ => BrowserEntryFactory.GetBrowserHelpers()),
            new StartupDiscoverySource(Localisation.Startup_ShortName_Service, _ => ServiceEntryFactory.GetServiceEntries())
        };







#nullable enable annotations
        public static void AssignStartupEntries(IEnumerable<ApplicationUninstallerEntry> allUninstallerEntries,
            IEnumerable<StartupEntryBase> allStartupEntries, IReadOnlyCollection<string> programFileRoots)
        {
            if (programFileRoots == null) throw new ArgumentNullException(nameof(programFileRoots));
            var startups = allStartupEntries.ToList();
            var uninstallers = allUninstallerEntries.ToList();

            if (startups.Count == 0)
                return;


            var roots = programFileRoots.ToArray();
            var normalizedRoots = new HashSet<string>(roots.Select(PathTools.NormalizeFilesystemPathForComparison)
                .OfType<string>(), StringComparer.OrdinalIgnoreCase);
            var candidates = uninstallers.Select(entry =>
            {
                var install = PathTools.NormalizeFilesystemPathForComparison(entry.InstallLocation);
                return (Entry: entry, Name: entry.DisplayNameTrimmed,
                    Install: install != null && entry.IsInstallLocationValid(roots) && !normalizedRoots.Contains(install) ? install : null,
                    Uninstall: PathTools.NormalizeFilesystemPathForComparison(entry.UninstallerLocation));
            }).ToArray();
            var inputs = new (StartupEntryBase Entry, string Name, string? Path, int DeepestInstall, int DeepestUninstall)[startups.Count];

            for (var index = 0; index < startups.Count; index++)
            {
                var startup = startups[index];
                var path = PathTools.NormalizeFilesystemPathForComparison(startup.CommandFilePath);
                var deepestInstall = 0;
                var deepestUninstall = 0;
                if (path != null)
                {
                    foreach (var candidate in candidates)
                    {
                        if (candidate.Install != null && PathTools.SubPathIsInsideBasePath(candidate.Install, path, false, true))
                            deepestInstall = Math.Max(deepestInstall, candidate.Install.Length);
                        if (!string.IsNullOrEmpty(candidate.Uninstall) && PathTools.SubPathIsInsideBasePath(candidate.Uninstall, path, false, true))
                            deepestUninstall = Math.Max(deepestUninstall, candidate.Uninstall.Length);
                    }
                }
                inputs[index] = (startup, startup.ProgramNameTrimmed, path, deepestInstall, deepestUninstall);
            }

            foreach (var candidate in candidates)
            {
                var positives = new List<StartupEntryBase>();
                foreach (var startup in inputs)
                {
                    if (startup.Name?.Equals(candidate.Name, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        positives.Add(startup.Entry);
                        continue;
                    }
                    if (startup.Path == null) continue;


                    if (candidate.Install != null && candidate.Install.Length == startup.DeepestInstall &&
                        PathTools.SubPathIsInsideBasePath(candidate.Install, startup.Path, false, true) ||
                        !string.IsNullOrEmpty(candidate.Uninstall) && candidate.Uninstall.Length == startup.DeepestUninstall &&
                        PathTools.SubPathIsInsideBasePath(candidate.Uninstall, startup.Path, false, true))
                        positives.Add(startup.Entry);
                }

                if (positives.Count > 0)
                    candidate.Entry.StartupEntries = positives;
            }
        }
#nullable restore annotations




        public static IEnumerable<StartupEntryBase> GetAllStartupItems(IEnumerable<StartupDiscoverySource> sources,
            Action<Exception> reportError)
        {
            if (sources == null) throw new ArgumentNullException(nameof(sources));
            if (reportError == null) throw new ArgumentNullException(nameof(reportError));
            return sources.SelectMany(source => source.GetEntries(reportError));
        }




        public static void OpenStartupEntryLocations(IEnumerable<StartupEntryBase> selection)
        {
            var startupEntryBases = selection as IList<StartupEntryBase> ?? selection.ToList();
            var regOpened = false;

            if (startupEntryBases.Any(x => x is TaskEntry))
                TaskService.Instance.StartSystemTaskSchedulerManager();

            var browserAddon = startupEntryBases.OfType<BrowserHelperEntry>().FirstOrDefault();
            if (browserAddon != null)
            {
                RegistryTools.OpenRegKeyInRegedit(browserAddon.FullLongName);
                regOpened = true;
            }

            foreach (var item in startupEntryBases)
            {
                if (item is StartupEntry s && s.IsRegKey)
                {
                    if (!regOpened)
                    {
                        RegistryTools.OpenRegKeyInRegedit(item.ParentLongName);
                        regOpened = true;
                    }
                }
                else if (!string.IsNullOrEmpty(item.FullLongName))
                    WindowsTools.OpenExplorerFocusedOnObject(item.FullLongName);
                else if (!string.IsNullOrEmpty(item.CommandFilePath))
                    WindowsTools.OpenExplorerFocusedOnObject(item.CommandFilePath);
            }
        }
    }
}
