#nullable enable
using System;
using System.Diagnostics;
using Klocman;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Klocman.Tools;
using UninstallTools.Properties;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;

namespace UninstallTools.Startup
{
    public static class StartupManager
    {

        internal static bool IsAccessFailure(Exception error) =>
            ExternalFailure.Deployment(error) || error is System.Management.ManagementException or
                System.Runtime.InteropServices.ExternalException or System.Xml.XmlException or InvalidDataException;

        public static IReadOnlyList<StartupDiscoverySource> CreateDefaultSources() => new[]
        {
            new StartupDiscoverySource(Localisation.StartupEntries, reportError => StartupEntryFactory.GetStartupItems(reportError)),
            new StartupDiscoverySource(Localisation.Startup_ShortName_Task, _ => TaskEntryFactory.GetTaskStartupEntries()),
            new StartupDiscoverySource(Localisation.Startup_ShortName_Service, _ => ServiceEntryFactory.GetServiceEntries())
        };

        public static void AssignStartupEntries(IEnumerable<ApplicationUninstallerEntry> allUninstallerEntries,
            IEnumerable<StartupEntryBase> allStartupEntries, IReadOnlyCollection<string> programFileRoots)
        {
            ArgumentNullException.ThrowIfNull(allUninstallerEntries);
            ArgumentNullException.ThrowIfNull(allStartupEntries);
            ArgumentNullException.ThrowIfNull(programFileRoots);

            var roots = new HashSet<string>(programFileRoots.Select(PathTools.NormalizeFilesystemPathForComparison)
                .OfType<string>(), StringComparer.OrdinalIgnoreCase);
            var capacity = allUninstallerEntries.TryGetNonEnumeratedCount(out var count) ? count * 2 : 0;
            var directories = new Dictionary<string, (ApplicationUninstallerEntry First, List<ApplicationUninstallerEntry>? Shared)>(
                capacity, StringComparer.OrdinalIgnoreCase);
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

        public static IEnumerable<StartupEntryBase> GetAllStartupItems(IEnumerable<StartupDiscoverySource> sources,
            Action<Exception> reportError)
        {
            ArgumentNullException.ThrowIfNull(sources);
            ArgumentNullException.ThrowIfNull(reportError);
            return sources.SelectMany(source => source.GetEntries(reportError));
        }

        public static void OpenStartupEntryLocations(IEnumerable<StartupEntryBase> selection)
        {
            ArgumentNullException.ThrowIfNull(selection);
            var openedRegistry = false;
            var openedTasks = false;
            var openedServices = false;
            foreach (var item in selection)
            {
                switch (item)
                {
                    case TaskEntry when !openedTasks:
                        Process.Start(WindowsCommands.ScheduledTasks())?.Dispose();
                        openedTasks = true;
                        break;
                    case ServiceEntry when !openedServices:
                        Process.Start(WindowsCommands.Services())?.Dispose();
                        openedServices = true;
                        break;
                    case StartupEntry { IsRegKey: true } when !openedRegistry:
                        RegistryTools.OpenRegKeyInRegedit(item.ParentLongName);
                        openedRegistry = true;
                        break;
                    case StartupEntry { IsRegKey: false, FullLongName: { } path }:
                        WindowsTools.OpenExplorerFocusedOnObject(path);
                        break;
                }
            }
        }
    }
}
