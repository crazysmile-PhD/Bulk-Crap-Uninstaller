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
            ArgumentNullException.ThrowIfNull(allUninstallerEntries);
            ArgumentNullException.ThrowIfNull(allStartupEntries);
            ArgumentNullException.ThrowIfNull(programFileRoots);

            var roots = new HashSet<string>(programFileRoots.Select(PathTools.NormalizeFilesystemPathForComparison)
                .OfType<string>(), StringComparer.OrdinalIgnoreCase);
            allUninstallerEntries.TryGetNonEnumeratedCount(out var count);
            var directories = new Dictionary<string, (ApplicationUninstallerEntry First, List<ApplicationUninstallerEntry>? Shared)>(
                count * 2, StringComparer.OrdinalIgnoreCase);
            foreach (var app in allUninstallerEntries)
            {
                app.StartupEntries = [];
                Add(app.InstallLocation, app);
                Add(app.UninstallerLocation, app);
            }

            void Add(string? location, ApplicationUninstallerEntry app)
            {
                var key = PathTools.NormalizeFilesystemPathForComparison(location);
                if (key == null || key.Length <= 2 || roots.Contains(key) || UninstallToolsGlobalConfig.IsKnownFolder(location)) return;
                if (directories.TryAdd(key, (app, null))) return;
                var owners = directories[key];
                if (owners.First == app) return;
                if (owners.Shared == null) directories[key] = (owners.First, [app]);
                else if (owners.Shared[^1] != app) owners.Shared.Add(app);
            }

            // Walk only the parents of each executable. The first exact directory wins.
            // Display metadata can be missing, stale or shared between unrelated products.
            var index = directories.GetAlternateLookup<ReadOnlySpan<char>>();
            foreach (var startup in allStartupEntries)
            {
                startup.ExclusiveDirectory = null;
                var path = PathTools.NormalizeFilesystemPathForComparison(startup.CommandFilePath).AsSpan();
                while (true)
                {
                    var slash = path.LastIndexOf('/');
                    if (slash <= 2) break;
                    path = path[..slash];
                    if (!index.TryGetValue(path, out var key, out var owners)) continue;
                    Attach(owners.First, startup);
                    if (owners.Shared == null) startup.ExclusiveDirectory = key;
                    else foreach (var app in owners.Shared) Attach(app, startup);
                    break;
                }
            }

            static void Attach(ApplicationUninstallerEntry app, StartupEntryBase startup)
            {
                if (app.StartupEntries is not List<StartupEntryBase> entries)
                {
                    entries = [];
                    app.StartupEntries = entries;
                }
                entries.Add(startup);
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
