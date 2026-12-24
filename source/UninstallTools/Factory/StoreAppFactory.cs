/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Threading;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using Klocman.Native;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class StoreAppFactory : IIndependantUninstallerFactory
    {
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
            return appEntries.Where(x => x.UninstallerKind == UninstallerType.StoreApp)
                .Select(x => GetPowerShellRemoveCommand(x.Comment))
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
                if (!data.ContainsKey("InstalledLocation") || !Directory.Exists(data["InstalledLocation"])) continue;

                var fullName = data["FullName"];
                var separatorIndex = fullName.IndexOf("_", StringComparison.Ordinal);
                var uninstallStr = $"\"{DiscoveryHelper.Store.ExecutablePath}\" /uninstall \"{fullName}\"";
                var isProtected = data.ContainsKey("IsProtected") && Convert.ToBoolean(data["IsProtected"], CultureInfo.InvariantCulture);
                var result = new ApplicationUninstallerEntry
                {
                    Comment = fullName,
                    CacheIdOverride = fullName,
                    RatingId = separatorIndex >= 0 ? fullName.Substring(0, separatorIndex) : fullName,
                    UninstallString = uninstallStr,
                    QuietUninstallString = uninstallStr,
                    RawDisplayName = string.IsNullOrEmpty(data["DisplayName"]) ? fullName : data["DisplayName"],
                    Publisher = data["PublisherDisplayName"],
                    IsValid = true,
                    UninstallerKind = UninstallerType.StoreApp,
                    InstallLocation = data["InstalledLocation"],
                    InstallDate = Directory.GetCreationTime(data["InstalledLocation"]),
                    IsProtected = isProtected,
                    SystemComponent = isProtected
                };

                if (File.Exists(data["Logo"]))
                {
                    try
                    {
                        result.DisplayIcon = data["Logo"];
                        result.IconBitmap = DrawingTools.IconFromImage(new Bitmap(data["Logo"]));
                    }
                    catch
                    {
                        result.DisplayIcon = null;
                        result.IconBitmap = null;
                    }
                }

                if (result.InstallLocation.StartsWith(windowsPath, StringComparison.InvariantCultureIgnoreCase))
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
