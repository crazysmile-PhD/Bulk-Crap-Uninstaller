/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using Klocman.WindowsInstaller;

namespace UninstallTools.Factory
{
    public static class ApplicationEntryTools
    {

        public static bool AreEntriesRelated(ApplicationUninstallerEntry baseEntry,
            ApplicationUninstallerEntry otherEntry, int minimumScore)
        {
            var score = AreEntriesRelated(baseEntry, otherEntry);
            return score > minimumScore;
        }

        public static int AreEntriesRelated(ApplicationUninstallerEntry baseEntry, ApplicationUninstallerEntry otherEntry)
        {
            if (PathTools.PathsEqual(baseEntry.InstallLocation, otherEntry.InstallLocation) ||
                PathTools.PathsEqual(baseEntry.UninstallString, otherEntry.UninstallString) ||
                otherEntry.IsOrphaned && EntryMatchIndex.DirectoryKey(otherEntry.InstallLocation) is { } location &&
                EntryMatchIndex.UninstallerParents(baseEntry).Contains(location, StringComparer.OrdinalIgnoreCase))
                return 100;

            return ScoreMetadata(baseEntry, otherEntry);
        }

        internal static int ScoreMetadata(ApplicationUninstallerEntry baseEntry, ApplicationUninstallerEntry otherEntry)
        {
            var score = 0;

            if(!string.IsNullOrEmpty(baseEntry.RatingId) && !string.IsNullOrEmpty(otherEntry.RatingId))
                AddScore(ref score, -5, 0, 10, baseEntry.RatingId == otherEntry.RatingId);

            if (!string.IsNullOrEmpty(baseEntry.InstallLocation) && !string.IsNullOrEmpty(otherEntry.InstallLocation))
                AddScore(ref score, -8, 0, -3, baseEntry.InstallLocation.Contains(otherEntry.InstallLocation,
                    StringComparison.InvariantCultureIgnoreCase));

            AddScore(ref score, -5, 0, 3, baseEntry.Is64Bit != MachineType.Unknown && otherEntry.Is64Bit != MachineType.Unknown ? baseEntry.Is64Bit == otherEntry.Is64Bit : null);
            AddScore(ref score, -3, -1, 5, CompareDates(baseEntry.InstallDate, otherEntry.InstallDate));

            AddScore(ref score, -2, 0, 5, CompareStrings(baseEntry.DisplayVersion, otherEntry.DisplayVersion, true));
            AddScore(ref score, -5, 0, 5, CompareStrings(baseEntry.Publisher, otherEntry.Publisher));

            if (string.IsNullOrEmpty(baseEntry.InstallLocation) && !string.IsNullOrEmpty(baseEntry.InstallSource) &&
                !string.IsNullOrEmpty(otherEntry.InstallLocation) && otherEntry.InstallLocation.Length >= 5)
            {
                AddScore(ref score, 0, 0, 5, baseEntry.InstallSource.Contains(
                    otherEntry.InstallLocation, StringComparison.InvariantCultureIgnoreCase));
            }

            var nameSimilarity = CompareStrings(baseEntry.DisplayName, otherEntry.DisplayName);
            AddScore(ref score, -5, -2, 8, nameSimilarity);
            if (!nameSimilarity.HasValue || nameSimilarity == false)
            {
                var trimmedSimilarity = CompareStrings(baseEntry.DisplayNameTrimmed, otherEntry.DisplayNameTrimmed);

                AddScore(ref score, -5, -2, 8, trimmedSimilarity);
            }

            AddScore(ref score, -2, -2, 5, CompareFolderName(baseEntry, otherEntry));
            return score;
        }

        private static bool? CompareFolderName(ApplicationUninstallerEntry entry, ApplicationUninstallerEntry other)
        {
            var folder = Path.GetFileName(other.InstallLocation);
            if (string.IsNullOrEmpty(folder)) return null;
            var name = entry.DisplayNameTrimmed;
            // A bare release number is part of the product name. Only an anonymous folder
            // with the very same publisher may omit it when comparing inventory metadata.
            if (folder.Length >= 5 && other.DisplayName.Length == 0 &&
                !string.IsNullOrWhiteSpace(entry.Publisher) &&
                string.Equals(entry.Publisher, other.Publisher, StringComparison.OrdinalIgnoreCase) &&
                name.Length > folder.Length + 1 && name[folder.Length] == ' ' &&
                name.StartsWith(folder, StringComparison.OrdinalIgnoreCase) &&
                !name.AsSpan(folder.Length + 1).ContainsAnyExceptInRange('0', '9')) return true;
            return CompareStrings(name.Length < 5 ? entry.DisplayName : name, folder);
        }

        private static bool? CompareDates(DateTime a, DateTime b)
        {
            if (a.IsDefault() || b.IsDefault())
                return null;

            var totalHours = Math.Abs((a - b).TotalHours);

            if (totalHours > 40) return null;

            if (totalHours <= 1)
                return true;

            if (a.TimeOfDay.TotalSeconds < 1 || b.TimeOfDay.TotalSeconds < 1)
                return null;

            return totalHours <= 1;
        }

        private static bool? CompareStrings(string a, string b, bool relaxMatchRequirement = false)
        {
            var lengthRequirement = !relaxMatchRequirement ? 5 : 4;
            if (a == null || (a.Length < lengthRequirement) || b == null || b.Length < lengthRequirement)
                return null;

            if (relaxMatchRequirement)
            {
                if (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal))
                    return true;
            }

            var changesRequired = Sift4.SimplestDistance(a, b, 3);
            return changesRequired == 0 || changesRequired < a.Length / 6;
        }

        private static void AddScore(ref int score, int failScore, int unsureScore, int successScore, bool? testResult)
        {
            if (!testResult.HasValue) score += unsureScore;
            else score = testResult.Value ? score + successScore : score + failScore;
        }

        public static bool PathPointsToMsiExec(string path) => MsiCommand.IsHost(path);

        public static string CleanupDisplayVersion(string version)
        {
            return version?.Replace(", ", ".").Replace(". ", ".").Replace(",", ".").Replace(". ", ".").Trim();
        }

        public static string ExtractDirectoryName(string uninstallerLocation)
        {
            if (!string.IsNullOrEmpty(uninstallerLocation))
            {
                try
                {
                    return Path.GetDirectoryName(uninstallerLocation);
                }
                catch (ArgumentException) { }
                catch (PathTooLongException) { }
            }

            return null;
        }

#nullable enable
        public static string? ExtractFullFilename(string? uninstallString) =>
            ProcessStartCommand.TryParse(uninstallString, out var command) ? command.FileName : null;
    }
}
