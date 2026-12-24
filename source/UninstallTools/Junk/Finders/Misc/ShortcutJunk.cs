/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Extensions;
using Klocman.Native;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Misc
{
    public class ShortcutJunk : JunkCreatorBase
    {
        private ICollection<Shortcut> _links;

        public override void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
            base.Setup(allUninstallers);

            _links = GetShortcuts();
        }

        private static IEnumerable<string> GetLnkFilesSafe(Environment.SpecialFolder directory, SearchOption option)
        {
            try
            {
                var root = Environment.GetFolderPath(directory);
                if (string.IsNullOrWhiteSpace(root) || FileSystemGuard.HasLink(root)) return Enumerable.Empty<string>();
                return Directory.GetFiles(root, "*.lnk", FileSystemGuard.ScanOptions(option));
            }
            catch (DirectoryNotFoundException) { return Enumerable.Empty<string>(); }
        }

        private static List<Shortcut> GetShortcuts()
        {
            var syspath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            var results = new List<Shortcut>();
            foreach (var linkFilename in
                GetLnkFilesSafe(Environment.SpecialFolder.Programs, SearchOption.AllDirectories)
                .Concat(GetLnkFilesSafe(Environment.SpecialFolder.CommonPrograms, SearchOption.AllDirectories))
                .Concat(GetLnkFilesSafe(Environment.SpecialFolder.DesktopDirectory, SearchOption.TopDirectoryOnly))
                .Concat(GetLnkFilesSafe(Environment.SpecialFolder.CommonDesktopDirectory, SearchOption.TopDirectoryOnly))
                .Distinct())
            {
                try
                {
                    var target = WindowsTools.ResolveShortcut(linkFilename);

                    if (string.IsNullOrEmpty(target) ||
                        PathTools.SubPathIsInsideBasePath(syspath, target, true, true) ||
                        PathTools.SubPathIsInsideBasePath(UninstallToolsGlobalConfig.AssemblyLocation, target, true, true))
                        continue;

                    results.Add(new Shortcut(linkFilename, target));
                }
                catch (Exception ex)
                {
                    var failMessage = "Failed to resolve shortcut: " + linkFilename;
                    Trace.WriteLine(failMessage);
                    Trace.WriteLine(ex);
                    Debug.Fail(failMessage);
                }
            }

            return results;
        }

        public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            var results = new List<FileSystemJunk>();

            if (!string.IsNullOrEmpty(target.InstallLocation))
            {
                results.AddRange(GetLinksPointingToLocation(entry => entry.InstallLocation, target)
                    .DoForEach(x => x.Confidence.Add(ConfidenceRecords.ExplicitConnection)));
            }

            if (target.UninstallerKind == UninstallerType.Steam)
            {
                results.AddRange(GetLinksPointingToSteamApp(target));
            }
            else
            {
                if (!string.IsNullOrEmpty(target.UninstallerFullFilename))
                {
                    results.AddRange(GetLinksPointingToLocation(entry => entry.UninstallerFullFilename, target, true)
                        .DoForEach(x => x.Confidence.Add(ConfidenceRecords.ExplicitConnection)));
                }

                if (!string.IsNullOrEmpty(target.UninstallerLocation))
                {
                    var exceptUninstallerShortcut = GetLinksPointingToLocation(entry => entry.UninstallerLocation, target)
                        .Where(possibleResult => results.All(result => !PathTools.PathsEqual(result.Path, possibleResult.Path)))
                        .ToList();

                    results.AddRange(exceptUninstallerShortcut);
                }
            }


            foreach (var junkNode in results.ToList())
            {
                var name = Path.GetFileNameWithoutExtension(junkNode.Path.Name);
                junkNode.Confidence.AddRange(ConfidenceGenerators.GenerateConfidence(name, target));

                if (junkNode.Confidence.IsEmpty)
                    results.Remove(junkNode);
            }

            return results;
        }




        private IEnumerable<FileSystemJunk> GetLinksPointingToSteamApp(ApplicationUninstallerEntry target)
        {
            if (!SteamFactory.TryGetAppId(target.RatingId ?? target.RegistryKeyName, out var appId)) yield break;
            foreach (var source in _links)
            {
                if (PointsToSteamApp(source.LinkTarget, appId))
                    yield return CreateJunkNode(source, target);
            }
        }

        internal static bool PointsToSteamApp(string link, uint appId) =>
            appId != 0 && (string.Equals(link, $"steam://rungameid/{appId}", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(link, $"steam://run/{appId}", StringComparison.OrdinalIgnoreCase));

        internal static bool PointsToLocation(string link, string target, bool exactFile)
        {
            var path = PathTools.NormalizeFilesystemPathForComparison(target);
            if (path == null || Path.GetDirectoryName(Path.GetFullPath(target)) == null) return false;
            var destination = PathTools.NormalizeFilesystemPathForComparison(link);
            return exactFile ? string.Equals(path, destination, StringComparison.OrdinalIgnoreCase) :
                PathTools.SubPathIsInsideBasePath(path, destination, false, true);
        }

        public override string CategoryName => Localisation.Junk_Shortcut_GroupName;

        private FileSystemJunk CreateJunkNode(Shortcut source, ApplicationUninstallerEntry entry)
        {
            return new FileSystemJunk(new FileInfo(source.LinkFilename), entry, this);
        }

        private IEnumerable<FileSystemJunk> GetLinksPointingToLocation(
            Func<ApplicationUninstallerEntry, string> targetSelector, ApplicationUninstallerEntry entry, bool exactFile = false)
        {
            var target = targetSelector(entry);
            var targetIsSafe = !GetOtherUninstallers(entry).Any(x => PathTools.PathsEqual(targetSelector(x), target));

            foreach (var source in _links)
            {
                if (PointsToLocation(source.LinkTarget, target, exactFile))
                {
                    var result = CreateJunkNode(source, entry);
                    if (!targetIsSafe)
                        result.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);
                    yield return result;
                }
            }
        }

        private sealed class Shortcut
        {
            public Shortcut(string linkFilename, string linkTarget)
            {
                LinkFilename = linkFilename;
                LinkTarget = linkTarget;
            }

            public string LinkFilename { get; }
            public string LinkTarget { get; }

            public override string ToString()
            {
                return LinkTarget;
            }
        }
    }
}