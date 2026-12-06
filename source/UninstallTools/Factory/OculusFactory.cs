/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class OculusFactory : IIndependantUninstallerFactory
    {
        private static string HelperPath { get; } = Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, @"OculusHelper.exe");
        private static bool IsHelperAvailable() => File.Exists(HelperPath);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
        {
            var results = new List<ApplicationUninstallerEntry>();
            if (!IsHelperAvailable()) return results;

            var output = FactoryTools.StartHelperAndReadOutput(HelperPath, "/query");
            if (string.IsNullOrEmpty(output)) return results;

            foreach (var data in FactoryTools.ExtractAppDataSetsFromHelperOutput(output))
            {
                if (!data.ContainsKey("CanonicalName")) continue;
                var name = data["CanonicalName"];
                if (string.IsNullOrEmpty(name)) continue;

                var entry = new ApplicationUninstallerEntry
                {
                    RatingId = name,

                    IsValid = true,
                    UninstallerKind = UninstallerType.Oculus,
                    InstallLocation = data["InstallLocation"],
                    DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(data["Version"]),
                    IsProtected = !bool.TryParse(data["IsCore"], out var isCore) || isCore,
                };

                if (!entry.IsProtected && data.TryGetValue("LibraryLocation", out var library) &&
                    Path.IsPathFullyQualified(library) && OculusCommandArgumentIsSafe(name) && OculusCommandArgumentIsSafe(library))
                    entry.UninstallString = $"\"{HelperPath}\" /uninstall \"{name}\" \"{library}\"";

                var executable = data["LaunchFile"];
                if (File.Exists(executable))
                {
                    ExecutableAttributeExtractor.FillInformationFromFileAttribs(entry, executable, true);
                    entry.DisplayIcon = executable;
                }

                if (Directory.Exists(entry.InstallLocation))
                    entry.InstallDate = Directory.GetCreationTime(entry.InstallLocation);

                if (string.IsNullOrEmpty(entry.RawDisplayName))
                    entry.RawDisplayName = name.Replace('-', ' ').ToTitleCase();

                results.Add(entry);
            }
            return results;
        }

        public string DisplayName => Localisation.Progress_AppStores_Oculus;

        private static bool OculusCommandArgumentIsSafe(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) < 0;
    }
}
