/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Globalization;
using System.IO;
using Klocman.IO;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class SteamFactory : IIndependantUninstallerFactory, IJunkCreator
    {
        internal const string RatingPrefix = "Steam App ";

        internal static bool TryGetAppId(string? ratingId, out uint appId)
        {
            appId = 0;
            return ratingId != null && ratingId.StartsWith(RatingPrefix, StringComparison.OrdinalIgnoreCase) &&
                   uint.TryParse(ratingId.AsSpan(RatingPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out appId) &&
                   appId is > 0 and <= int.MaxValue;
        }

        internal static string? ResolveSteamLocation(string? output)
        {
            // The probe reports failures via its exit code. "error" can be part of a valid directory name.
            var path = output?.Trim();
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
                path.AsSpan().ContainsAny('\r', '\n', '\0') || !Directory.Exists(path))
                return null;

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        #region IIndependantUninstallerFactory

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(
            ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, CancellationToken.None);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            return ReadEntries(DiscoveryHelper.ProbeSteamLocation(cancellationToken), () =>
                DiscoveryHelper.Steam.TryQuery(out var records, cancellationToken)
                    ? records : throw new FileNotFoundException(DiscoveryHelper.Steam.FileName));
        }

        internal static IList<ApplicationUninstallerEntry> ReadEntries(string? probe, Func<IEnumerable<Dictionary<string, string>>> query)
        {
            if (probe == null) return [];
            var steamLocation = ResolveSteamLocation(probe) ??
                throw new InvalidDataException("SteamHelper returned an invalid Steam installation directory.");
            var results = new List<ApplicationUninstallerEntry>();

            foreach (var data in query())
            {
                if (!data.TryGetValue("AppId", out var id) ||
                    !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId <= 0)
                    throw new InvalidDataException("SteamHelper returned an invalid AppId.");
                if (!data.TryGetValue("InstallDirectory", out var directory) ||
                    (!string.IsNullOrEmpty(directory) && !Path.IsPathFullyQualified(directory)))
                    throw new InvalidDataException("SteamHelper returned an invalid game directory.");

                var entry = new ApplicationUninstallerEntry
                {
                    DisplayName = data["Name"],
                    UninstallString = data["UninstallString"],
                    InstallLocation = directory,
                    UninstallerKind = UninstallerType.Steam,
                    IsValid = true,
                    IsOrphaned = true,
                    RatingId = RatingPrefix + appId.ToString(CultureInfo.InvariantCulture)
                };

                if (long.TryParse(data["SizeOnDisk"], out var bytes))
                    entry.EstimatedSize = FileSize.FromBytes(bytes);

                results.Add(entry);
            }

            results.Add(new ApplicationUninstallerEntry
            {
                WebsiteText = @"http://steampowered.com/",
                InstallLocation = steamLocation,
                DisplayIcon = Path.Combine(steamLocation, "Steam.exe"),
                DisplayName = "Steam",
                UninstallerKind = UninstallerType.Nsis,
                UninstallString = Path.Combine(steamLocation, "uninstall.exe"),
                IsOrphaned = false,
                RatingId = "Steam",
                IsValid = File.Exists(Path.Combine(steamLocation, "uninstall.exe")),
                InstallDate = Directory.GetCreationTime(steamLocation),
                Publisher = "Valve Corporation",

                EstimatedSize = FileSize.FromKilobytes(1024 * 700)
            });

            return results;
        }

        public string DisplayName => Localisation.Progress_AppStores_Steam;

        #endregion

        #region IJunkCreator

        private static readonly string[] TempFolderNames = { "downloading", "shadercache", "temp" };
        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) { }
        public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (target.UninstallerKind != UninstallerType.Steam ||
                string.IsNullOrWhiteSpace(target.InstallLocation) || !Path.IsPathFullyQualified(target.InstallLocation) ||
                !TryGetAppId(target.RatingId, out var appId))
                yield break;

            var directory = new DirectoryInfo(target.InstallLocation);
            if (directory.Parent is not { Parent: { } steamApps } common ||
                !string.Equals(common.Name, "common", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(steamApps.Name, "steamapps", StringComparison.OrdinalIgnoreCase))
                yield break;

            var appIdStr = appId.ToString(CultureInfo.InvariantCulture);
            foreach (var cacheFolderName in TempFolderNames)
            {
                var subpath = Path.Combine(steamApps.FullName, cacheFolderName, appIdStr);
                try
                {
                    if ((File.GetAttributes(subpath) & FileAttributes.Directory) == 0) continue;
                }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }

                var junk = new FileSystemJunk(new DirectoryInfo(subpath), target, this);
                junk.Confidence.Add(ConfidenceRecords.ExplicitConnection);
                junk.Confidence.Add(4);
                yield return junk;
            }
        }

        public string CategoryName { get; } = Localisation.UninstallerType_Steam;

        #endregion
    }
}
