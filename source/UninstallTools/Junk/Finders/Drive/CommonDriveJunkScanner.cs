/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Drive
{
    public class CommonDriveJunkScanner : JunkCreatorBase
    {
        private readonly string[] _searchRoots;
        private IEnumerable<DirectoryInfo> _foldersToCheck;

        public CommonDriveJunkScanner(IEnumerable<string> searchRoots)
        {
            _searchRoots = searchRoots?.ToArray() ?? throw new ArgumentNullException(nameof(searchRoots));
        }

        public override void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
            base.Setup(allUninstallers);

            var folders = new List<DirectoryInfo>();
            foreach (var root in _searchRoots)
            {
                if (string.IsNullOrWhiteSpace(root) || JunkPath.HasLink(root)) continue;
                try
                {
                    if ((File.GetAttributes(root) & FileAttributes.Directory) == 0)
                        throw new IOException($"Junk scan root is not a directory: {root}");
                    folders.Add(new DirectoryInfo(root));
                }
                catch (DirectoryNotFoundException) { }
                catch (FileNotFoundException) { }
            }
            _foldersToCheck = folders.DistinctBy(dir => dir.FullName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            return _foldersToCheck.SelectMany(x => FindJunkRecursively(x, target));
        }

        public override string CategoryName => Localisation.Junk_Drive_GroupName;

        private IEnumerable<FileSystemJunk> FindJunkRecursively(DirectoryInfo directory, ApplicationUninstallerEntry uninstaller, int level = 0)
        {
            var added = new List<FileSystemJunk>();
            IEnumerable<FileSystemJunk> results = added;

            try
            {
                var dirs = directory.GetDirectories();

                foreach (var dir in dirs)
                {
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 || UninstallToolsGlobalConfig.IsSystemDirectory(dir))
                        continue;

                    FileSystemJunk newNode = null;
                    if (!UninstallToolsGlobalConfig.IsKnownFolder(dir))
                    {
                        var generatedConfidence = GenerateConfidence(dir.GetNameWithoutExtension(), directory.FullName, uninstaller, level).ToList();

                        if (generatedConfidence.Any())
                        {
                            newNode = new FileSystemJunk(dir, uninstaller, this);
                            newNode.Confidence.AddRange(generatedConfidence);

                            if (CheckIfDirIsStillUsed(dir.FullName, GetOtherInstallLocations(uninstaller)))
                                newNode.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);

                            added.Add(newNode);
                        }
                    }

                    if (level > 1) continue;

                    var junkNodes = FindJunkRecursively(dir, uninstaller, level + 1).ToList();
                    // ReSharper disable once PossibleMultipleEnumeration
                    results = results.Concat(junkNodes);

                    if (newNode != null)
                    {

                        if (!dir.GetFiles().Any())
                        {
                            var subDirs = dir.GetDirectories();
                            if (!subDirs.Any() || subDirs.All(d => junkNodes.Any(y => PathTools.PathsEqual(d.FullName, y.Path.FullName))))
                                newNode.Confidence.Add(ConfidenceRecords.AllSubdirsMatched);
                        }
                    }
                }

                ConfidenceGenerators.TestForSimilarNames(uninstaller, AllUninstallers, added.Select(x => new KeyValuePair<JunkResultBase, string>(x, x.Path.GetNameWithoutExtension())).ToList());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Failed to scan directory {directory.FullName}: {ex.Message}", ex);
            }

            // ReSharper disable once PossibleMultipleEnumeration
            return results;
        }

        private static IEnumerable<ConfidenceRecord> GenerateConfidence(string itemName, string itemParentPath,
            ApplicationUninstallerEntry uninstaller, int level)
        {
            var baseOutput = ConfidenceGenerators.GenerateConfidence(itemName, itemParentPath, level, uninstaller).ToList();

            if (!baseOutput.Any(x => x.Change > 0))
                return Enumerable.Empty<ConfidenceRecord>();

            if (UninstallToolsGlobalConfig.QuestionableDirectoryNames.Contains(itemName, StringComparison.OrdinalIgnoreCase))
                baseOutput.Add(ConfidenceRecords.QuestionableDirectoryName);

            return baseOutput;
        }
    }
}
