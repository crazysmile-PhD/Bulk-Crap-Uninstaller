/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Threading;
using System.Drawing;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class StoreAppFactory : IIndependantUninstallerFactory
    {
        internal bool LoadIcons { get; init; } = true;

        public static string GetPowerShellRemoveCommand(string fullName)
        {
            ArgumentNullException.ThrowIfNull(fullName);
            if (string.IsNullOrWhiteSpace(fullName))
                throw new ArgumentException("A package full name is required.", nameof(fullName));
            // PowerShell treats these typographic characters as single quotes too.
            var quotedName = fullName.Replace("'", "''", StringComparison.Ordinal)
                .Replace("\u2018", "\u2018\u2018", StringComparison.Ordinal)
                .Replace("\u2019", "\u2019\u2019", StringComparison.Ordinal)
                .Replace("\u201A", "\u201A\u201A", StringComparison.Ordinal)
                .Replace("\u201B", "\u201B\u201B", StringComparison.Ordinal);
            return $"Remove-AppxPackage -package '{quotedName}' -confirm:$false";
        }

        public static string[] ToPowerShellRemoveCommands(IEnumerable<ApplicationUninstallerEntry> appEntries)
        {
            return appEntries.Where(x => x.UninstallerKind == UninstallerType.StoreApp && !x.IsProtected && !x.SystemComponent &&
                    StorePackage.IsFullName(x.CacheIdOverride))
                .Select(x => GetPowerShellRemoveCommand(x.CacheIdOverride!))
                .ToArray();
        }

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(
            ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, CancellationToken.None);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            if (!DiscoveryHelper.Store.TryQuery(out var records, cancellationToken)) return [];
            var results = new List<ApplicationUninstallerEntry>();
            var windowsPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            foreach (var data in records)
            {
                if (!data.TryGetValue("InstalledLocation", out var location) || !Directory.Exists(location)) continue;

                var fullName = data["FullName"];
                if (!StorePackage.IsFullName(fullName)) throw new InvalidDataException("Invalid package identity.");
                var separatorIndex = fullName.IndexOf('_', StringComparison.Ordinal);
                var uninstallStr = $"\"{DiscoveryHelper.Store.ExecutablePath}\" /uninstall \"{fullName}\"";
                var isProtected = !data.TryGetValue("IsProtected", out var flag) || !bool.TryParse(flag, out var protect) || protect;
                var result = new ApplicationUninstallerEntry
                {
                    Comment = fullName,
                    CacheIdOverride = fullName,
                    RatingId = fullName[..separatorIndex],
                    UninstallString = uninstallStr,
                    QuietUninstallString = uninstallStr,
                    RawDisplayName = string.IsNullOrEmpty(data["DisplayName"]) ? fullName : data["DisplayName"],
                    Publisher = data["PublisherDisplayName"],
                    IsValid = true,
                    UninstallerKind = UninstallerType.StoreApp,
                    InstallLocation = location,
                    InstallDate = Directory.GetCreationTime(location),
                    IsProtected = isProtected,
                    SystemComponent = isProtected
                };

                if (File.Exists(data["Logo"]))
                {
                    try
                    {
                        result.DisplayIcon = data["Logo"];
                        if (LoadIcons)
                        {
                            using var logo = new Bitmap(data["Logo"]);
                            result.IconBitmap = DrawingTools.IconFromImage(logo);
                        }
                    }
                    catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException or System.Runtime.InteropServices.ExternalException)
                    {
                        result.DisplayIcon = null;
                        result.IconBitmap = null;
                    }
                }

                if (result.InstallLocation.StartsWith(windowsPath, StringComparison.OrdinalIgnoreCase))
                {
                    result.SystemComponent = true;

                }

                results.Add(result);
            }

            return results;
        }

        public string DisplayName => Localisation.Progress_AppStores_WinStore;
    }
}
