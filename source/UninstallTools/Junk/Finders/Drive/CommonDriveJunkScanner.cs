/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Drive
{
    public class CommonDriveJunkScanner : JunkCreatorBase, IReportingJunkCreator
    {
        private readonly string[] _searchRoots;
        private Lazy<DriveDirectorySnapshot[]>? _roots;
        private Action<string> _reportProgress = _ => { };

        public CommonDriveJunkScanner(IEnumerable<string> searchRoots)
        {
            _searchRoots = searchRoots?.ToArray() ?? throw new ArgumentNullException(nameof(searchRoots));
        }

        public override void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
            => Setup(allUninstallers, error => throw error, _ => { });

        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers,
            Action<Exception> reportError, Action<string> reportProgress)
        {
            base.Setup(allUninstallers);
            _reportProgress = reportProgress;
            _roots = new Lazy<DriveDirectorySnapshot[]>(() =>
                DriveDirectorySnapshot.Read(_searchRoots, reportError, reportProgress).ToArray());
        }

        public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (_roots == null) throw new InvalidOperationException("Set up the scanner before scanning for leftovers.");
            var matches = new List<FileSystemJunk>();
            var matcher = new ProductNameMatcher(target);
            foreach (var root in _roots.Value)
                MatchChildren(root, target, matcher, matches);
            return matches;
        }

        public override string CategoryName => Localisation.Junk_Drive_GroupName;

        private bool MatchChildren(DriveDirectorySnapshot parent, ApplicationUninstallerEntry target,
            ProductNameMatcher matcher, List<FileSystemJunk> matches, int depth = 0)
        {
            _reportProgress(parent.Directory.FullName);
            List<KeyValuePair<JunkResultBase, string>>? siblings = null;
            var allMatched = parent.AllChildrenScanned;
            foreach (var child in parent.Children)
            {
                FileSystemJunk? node = null;
                var score = child.KnownFolder ? -1 : matcher.Match(child.Name);
                if (score >= 0)
                {
                    var evidence = ConfidenceGenerators.GenerateConfidence(child.Name, score,
                        parent.Directory.FullName, depth, target).ToList();
                    if (evidence.Any(record => record.Change > 0))
                    {
                        node = new FileSystemJunk(child.Directory, target, this);
                        node.Confidence.AddRange(evidence);
                        if (UninstallToolsGlobalConfig.QuestionableDirectoryNames.Contains(child.Name, StringComparer.OrdinalIgnoreCase))
                            node.Confidence.Add(ConfidenceRecords.QuestionableDirectoryName);
                        if (CheckIfDirIsStillUsed(child.Directory.FullName, GetOtherInstallLocations(target)))
                            node.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);

                        matches.Add(node);
                        (siblings ??= []).Add(new(node, child.Name));
                    }
                }

                if (node == null) allMatched = false;
                if (depth < 2 && MatchChildren(child, target, matcher, matches, depth + 1) &&
                    node != null && node.CanReview && !child.Directory.EnumerateFiles().Any())
                    node.Confidence.Add(ConfidenceRecords.AllSubdirsMatched);
            }

            if (siblings != null) ConfidenceGenerators.TestForSimilarNames(target, AllUninstallers, siblings);
            return allMatched;
        }
    }
}
