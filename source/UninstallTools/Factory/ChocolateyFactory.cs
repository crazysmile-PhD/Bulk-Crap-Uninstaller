using Klocman.Tools;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public sealed class ChocolateyFactory : IIndependantUninstallerFactory
    {
        private static readonly string[] NewlineSeparators = StringTools.NewLineChars.ToArray();

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, CancellationToken.None);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            var chocoFullFilename = PathTools.GetFullPathOfExecutable("choco.exe");
            if (string.IsNullOrEmpty(chocoFullFilename)) return [];
            string Query(string args) => DiscoveryQuery.Read(new ProcessStartInfo(chocoFullFilename, args), Encoding.Default, cancellationToken);
            var versionString = Query("--version").Trim();
            if (!Version.TryParse(versionString, out var version))
                throw new InvalidDataException("Failed to parse Chocolatey version: " + versionString);

            var result = Query(version.Major >= 2 ? "list -nocolor --detail" : "list -lo -nocolor --detail");
            return ParsePackages(chocoFullFilename, result);
        }

        internal static List<ApplicationUninstallerEntry> ParsePackages(string chocoFullFilename, string result)
        {
            var results = new List<ApplicationUninstallerEntry>();
            if (string.IsNullOrWhiteSpace(result)) return results;

            // The last package may have neither a count footer nor a trailing newline.
            var headers = Regex.Matches(result, @"^(\w[\w.+-]*)[ \t]+(\S[^\r\n]*)\r?\n Title:", RegexOptions.Multiline);
            for (var index = 0; index < headers.Count; index++)
            {
                var header = headers[index];
                var name = header.Groups[1].Value;
                var version = header.Groups[2].Value.Trim();
                var end = index + 1 < headers.Count ? headers[index + 1].Index : result.Length;
                var kvps = ExtractPackageInformation(result[header.Index..end]);
                var entry = new ApplicationUninstallerEntry();

                entry.RawDisplayName = kvps.TryGetValue("Title", out var title) && !string.IsNullOrWhiteSpace(title) ? title : name;

                entry.DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(version);
                entry.RatingId = "Choco " + name;
                entry.UninstallerKind = UninstallerType.Chocolatey;

                AddInfo(entry, kvps, "Summary", (e, s) => e.Comment = s);
                if (string.IsNullOrEmpty(entry.Comment))
                {
                    AddInfo(entry, kvps, "Description", (e, s) => e.Comment = s);
                    if (string.IsNullOrEmpty(entry.Comment))
                        AddInfo(entry, kvps, "Tags", (e, s) => e.Comment = s);
                }

                AddInfo(entry, kvps, "Documentation", (e, s) => e.AboutUrl = s);
                if (string.IsNullOrEmpty(entry.AboutUrl))
                {
                    AddInfo(entry, kvps, "Software Site", (e, s) => e.AboutUrl = s);
                    if (string.IsNullOrEmpty(entry.AboutUrl))
                        AddInfo(entry, kvps, "Chocolatey Package Source", (e, s) => e.AboutUrl = s);
                }

                var psc = new ProcessStartCommand(chocoFullFilename, $"uninstall {name} -y -r");

                entry.UninstallString = psc.ToString();

                if (entry.RawDisplayName == "Chocolatey")
                    entry.InstallLocation = GetChocoInstallLocation(chocoFullFilename);


                psc.Arguments += " -n --skipautouninstaller";
                var junk = new Junk.Containers.RunProcessJunk(entry, null, psc, Localisation.ChocolateyFactory_UninstallInChocolateyJunkName);
                junk.Confidence.Add(Junk.Confidence.ConfidenceRecords.ExplicitConnection);
                junk.Confidence.Add(4);
                entry.AdditionalJunk.Add(junk);

                results.Add(entry);
            }

            var count = Regex.Match(result, @"^(\d+) packages? installed\.?\r?$", RegexOptions.Multiline);
            if (count.Success && int.TryParse(count.Groups[1].Value, out var expected) && expected != results.Count)
                throw new InvalidDataException($"Chocolatey reported {expected} packages but returned {results.Count} readable entries.");
            return results;
        }

        private static string GetChocoInstallLocation(string chocoFullFilename)
        {

            var chocoLocation = Path.GetDirectoryName(chocoFullFilename);
            if (chocoLocation != null && chocoLocation.EndsWith(@"\bin", StringComparison.OrdinalIgnoreCase))
                return chocoLocation.Substring(0, chocoLocation.Length - 4);
            return chocoLocation;
        }

        private static void AddInfo(ApplicationUninstallerEntry target, Dictionary<string, string> source,
            string key, Action<ApplicationUninstallerEntry, string> setter)
        {
            if (source.TryGetValue(key, out var val))
            {
                try
                {
                    setter(target, val);
                }
                catch (SystemException ex)
                {
                    Trace.WriteLine(@"Exception while extracting info from choco: " + ex.Message);
                }
            }
        }

        private static Dictionary<string, string> ExtractPackageInformation(string result)
        {

            var lines = result.Split(NewlineSeparators, StringSplitOptions.RemoveEmptyEntries)
                .Where(x => x.Length > 2 && x[0] == ' ' && x[1] != ' ' && x.Contains(": "))
                .Select(x => x.TrimStart())
                .SelectMany(x => x.Split(new[] { " | " }, StringSplitOptions.None));

            var kvps = new Dictionary<string, string>();
            foreach (var line in lines)
            {
                var i = line.IndexOf(": ", StringComparison.Ordinal);
                if (i <= 0) continue;

                var key = line.Substring(0, i);
                var val = line.Substring(i + 2);
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val)) continue;

                kvps.Add(key, val);
            }

            return kvps;
        }

        public string DisplayName => Localisation.Progress_AppStores_Chocolatey;
    }
}
