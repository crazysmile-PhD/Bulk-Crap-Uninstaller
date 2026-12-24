/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class OculusFactory : IIndependantUninstallerFactory
    {
        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, CancellationToken.None);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            if (!DiscoveryHelper.Oculus.TryQuery(out var records, cancellationToken)) return [];
            var results = new List<ApplicationUninstallerEntry>();

            foreach (var data in records)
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
                    entry.UninstallString = $"\"{DiscoveryHelper.Oculus.ExecutablePath}\" /uninstall \"{name}\" \"{library}\"";

                var executable = data["LaunchFile"];
                if (File.Exists(executable))
                {
                    ExecutableAttributeExtractor.FillInformationFromFileAttribs(entry, executable, true);
                    entry.DisplayIcon = executable;
                }

                if (Directory.Exists(entry.InstallLocation))
                    entry.InstallDate = Directory.GetCreationTime(entry.InstallLocation);

                if (string.IsNullOrEmpty(entry.RawDisplayName))
                    entry.RawDisplayName = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('-', ' ').Trim());

                results.Add(entry);
            }
            return results;
        }

        public string DisplayName => Localisation.Progress_AppStores_Oculus;

        private static readonly SearchValues<char> UnsafeCharacters = SearchValues.Create("\"\r\n\0");

        private static bool OculusCommandArgumentIsSafe(string value) =>
            !string.IsNullOrWhiteSpace(value) && !value.AsSpan().ContainsAny(UnsafeCharacters);
    }
}
