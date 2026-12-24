/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable annotations
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class DirectoryFactory : IUninstallerFactory
    {
        private readonly IEnumerable<ApplicationUninstallerEntry> _existingUninstallerEntries;
        private readonly bool _autoDetectCustomProgramFiles;
        private readonly bool _autoDetectScanRemovable;
        private readonly string[] _customProgramFiles;
        private readonly Action<string?, string?>? _recordNoteTransfer;

        public DirectoryFactory(IEnumerable<ApplicationUninstallerEntry> existing,
            bool autoDetectCustomProgramFiles, bool autoDetectScanRemovable, IEnumerable<string> customProgramFiles,
            Action<string?, string?>? recordNoteTransfer = null)
        {
            _existingUninstallerEntries = existing;
            _autoDetectCustomProgramFiles = autoDetectCustomProgramFiles;
            _autoDetectScanRemovable = autoDetectScanRemovable;
            _customProgramFiles = customProgramFiles?.ToArray() ?? throw new ArgumentNullException(nameof(customProgramFiles));
            _recordNoteTransfer = recordNoteTransfer;
        }

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, new PhysicalDriveMap());

        internal IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            PhysicalDriveMap drives, Action<Exception>? reportError = null)
        {
            progressCallback(new ListGenerationProgress(0, -1, Localisation.Progress_DriveScan_Gathering));

            var existingUninstallers = _existingUninstallerEntries.ToList();

            var pfDirs = UninstallToolsGlobalConfig.GetProgramFilesDirectories(_customProgramFiles, reportError);
            var dirsToSkip = GetDirectoriesToSkip(existingUninstallers, pfDirs).ToList();

            var itemsToScan = GetDirectoriesToScan(existingUninstallers, pfDirs, dirsToSkip, reportError).ToList();
            var failures = new ConcurrentQueue<Exception>();
            var buckets = drives.Group(itemsToScan, directory => directory.Root.Name);
            var partitions = ThreadedWorkSpreader.Run(buckets, count => new List<ApplicationUninstallerEntry>(count),
                directory => directory.FullName, ScanAndMerge, progressCallback);
            foreach (var failure in failures) reportError?.Invoke(failure);

            var results = new List<ApplicationUninstallerEntry>();
            foreach (var partition in partitions)
                ApplicationEntryMerger.MergeResults(results, partition, null, _recordNoteTransfer);
            return results;

            void ScanAndMerge(DirectoryInfo directory, List<ApplicationUninstallerEntry> entries)
            {
                if (ShouldSkipDirectory(directory))
                    return;

                ApplicationEntryMerger.MergeResults(entries, ScanDirectory(directory, dirsToSkip, failures.Enqueue), null, _recordNoteTransfer);
            }
        }




        private IEnumerable<DirectoryInfo> GetDirectoriesToScan(IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<DirectoryInfo> pfDirs, IEnumerable<string> dirsToSkip, Action<Exception>? reportError)
        {
            var pfDirectories = pfDirs.ToList();

            if (_autoDetectCustomProgramFiles)
            {
                var extraPfDirectories = FindExtraPfDirectories(existingUninstallers)
                  .Where(extraDir => !extraDir.FullName.Contains(@"\Common Files", StringComparison.InvariantCultureIgnoreCase))
                  .Where(extraDir => pfDirectories.All(pfDir => !PathTools.PathsEqual(pfDir.FullName, extraDir.FullName)));

                pfDirectories.AddRange(extraPfDirectories);

                string[] goodNames =
                {
                    "Apps", "App", "Applications", "Programs", "Games", "Game",
                    "Portable", "PortableApplications", "PortablePrograms", "PortableGames",
                    "PortableApps", "LiberKey"
                };

                IEnumerable<DirectoryInfo> FindDirsOnDrive(DriveInfo d)
                {
                    return d.RootDirectory.GetDirectories().Where(x => goodNames.Contains(x.Name, StringComparison.InvariantCultureIgnoreCase));
                }

                var drives = DriveInfo.GetDrives();
                foreach (var driveInfo in drives)
                {
                    if (!driveInfo.IsReady) continue;
                    switch (driveInfo.DriveType)
                    {
                        case DriveType.Fixed:
                            try
                            {
                                pfDirectories.AddRange(FindDirsOnDrive(driveInfo));
                            }
                            catch (SystemException ex) when (ex is not OperationCanceledException)
                            {
                                Trace.WriteLine(ex);
                                reportError?.Invoke(ex);
                            }
                            break;

                        case DriveType.Removable:
                            if (_autoDetectScanRemovable)
                                goto case DriveType.Fixed;
                            break;

                        case DriveType.Network:

                            break;

                        case DriveType.Unknown:
                        case DriveType.NoRootDirectory:
                        case DriveType.CDRom:
                        case DriveType.Ram:

                            break;
                    }
                }
            }

            var directoriesToSkip = dirsToSkip.ToList();


            var directoriesToCheck = pfDirectories.SelectMany(x =>
            {
                try
                {
                    return x.GetDirectories();
                }
                catch (SystemException ex) when (ex is not OperationCanceledException)
                {
                    Trace.WriteLine(ex);
                    reportError?.Invoke(ex);
                }
                return Enumerable.Empty<DirectoryInfo>();
            });


            return directoriesToCheck.Where(check => !directoriesToSkip.Any(skip =>
                check.FullName.StartsWith(skip, StringComparison.InvariantCultureIgnoreCase)))
                .Distinct((pair, otherPair) => PathTools.PathsEqual(pair.FullName, otherPair.FullName));
        }




        private static IEnumerable<string> GetDirectoriesToSkip(IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<DirectoryInfo> pfDirectories)
        {
            var dirs = new List<string>();
            foreach (var x in existingUninstallers)
            {
                dirs.Add(x.InstallLocation);
                dirs.Add(x.UninstallerLocation);

                if (string.IsNullOrEmpty(x.DisplayIcon)) continue;
                try
                {
                    var iconFilename = x.DisplayIcon.Contains('.')
                        ? ProcessTools.SeparateArgsFromCommand(x.DisplayIcon).FileName
                        : x.DisplayIcon;

                    dirs.Add(PathTools.GetDirectory(iconFilename));
                }
                catch
                {

                }
            }

            return dirs.Where(x => !string.IsNullOrEmpty(x)).Distinct()
                .Where(x => !pfDirectories.Any(pfd => pfd.FullName.Contains(x, StringComparison.InvariantCultureIgnoreCase)));
        }

        private static IEnumerable<DirectoryInfo> FindExtraPfDirectories(IEnumerable<ApplicationUninstallerEntry> existingUninstallers)
        {
            var extraSearchLocations = existingUninstallers
                .Select(x => x.InstallLocation)
                .Where(x => !string.IsNullOrEmpty(x))
                .Select(s =>
                {
                    try
                    {
                        return Path.GetDirectoryName(s);
                    }
                    catch (ArgumentException)
                    {
                        return null;
                    }
                }).Where(x => x != null)
                .GroupBy(x => x.ToLowerInvariant())

                .Where(g => g.Take(2).Count() == 2)
                .Select(g => g.Key);

            return extraSearchLocations.Select(x =>
            {
                try
                {
                    var directoryInfo = new DirectoryInfo(PathTools.PathToNormalCase(x).TrimEnd('\\'));
                    return directoryInfo.Exists ? directoryInfo : null;
                }
                catch
                {
                    return null;
                }
            }).Where(x => x != null);
        }


        private static void CreateFromDirectoryHelper(ICollection<ApplicationUninstallerEntry> results,
            DirectoryInfo directory, int level, ICollection<string> dirsToSkip, Action<Exception>? reportError)
        {

            if (level > 2 || dirsToSkip.Any(x => directory.FullName.Contains(x, StringComparison.InvariantCultureIgnoreCase)))
                return;


            AppExecutablesSearcher.ScanDirectoryResult result;

            try
            {
                result = AppExecutablesSearcher.ScanDirectory(directory, reportError);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                reportError?.Invoke(ex);
                return;
            }

            if (result.ExecutableFiles.Count > 40)
                return;

            var anyFiles = result.ExecutableFiles.Any();
            if (UninstallToolsGlobalConfig.IsKnownFolder(directory) || !anyFiles && !result.BinSubdirs.Any())
            {
                foreach (var dir in result.OtherSubdirs)
                    CreateFromDirectoryHelper(results, dir, level + 1, dirsToSkip, reportError);
            }
            else if (anyFiles)
            {
                var entry = new ApplicationUninstallerEntry();


                if (level > 0 && directory.Name.StartsWithAny(AppExecutablesSearcher.BinaryDirectoryNames, StringComparison.OrdinalIgnoreCase))
                {
                    entry.InstallLocation = directory.Parent?.FullName;
                    entry.RawDisplayName = directory.Parent?.Name;
                }
                else
                {
                    entry.InstallLocation = directory.FullName;
                    entry.RawDisplayName = directory.Name;

                    if (level > 0)
                        entry.Publisher = directory.Parent?.Name;
                }

                var sorted = AppExecutablesSearcher.SortListExecutables(result.ExecutableFiles, entry.DisplayNameTrimmed).ToArray();
                entry.SortedExecutables = sorted.Select(x => x.FullName).ToArray();

                entry.InstallDate = directory.CreationTime;



                var compareBestMatchFile = sorted.First();
                ExecutableAttributeExtractor.FillInformationFromFileAttribs(entry, compareBestMatchFile.FullName, false);

                results.Add(entry);
            }
        }




        public static IEnumerable<ApplicationUninstallerEntry> TryCreateFromDirectory(
            DirectoryInfo directory, ICollection<string> dirsToSkip)
            => ScanDirectory(directory, dirsToSkip);

        internal static List<ApplicationUninstallerEntry> ScanDirectory(DirectoryInfo directory, ICollection<string> dirsToSkip,
            Action<Exception>? reportError = null)
        {
            if (directory == null)
                throw new ArgumentNullException(nameof(directory));

            var results = new List<ApplicationUninstallerEntry>();

            CreateFromDirectoryHelper(results, directory, 0, dirsToSkip, reportError);

            foreach (var tempEntry in results)
            {
                if (tempEntry.Is64Bit == MachineType.Unknown)
                    tempEntry.Is64Bit = UninstallToolsGlobalConfig.IsPathInsideProgramFiles(directory.FullName);

                tempEntry.IsRegistered = false;
                tempEntry.IsOrphaned = true;
            }

            return results;
        }

        private static bool ShouldSkipDirectory(DirectoryInfo directory) =>
            UninstallToolsGlobalConfig.IsSystemDirectory(directory) ||
            directory.Name.StartsWith("Windows", StringComparison.InvariantCultureIgnoreCase);

        public static IEnumerable<ApplicationUninstallerEntry> TryCreateFromDirectory(
            DirectoryInfo directoryToScan, IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<string> customProgramFiles)
        {
            if (ShouldSkipDirectory(directoryToScan))
                return Enumerable.Empty<ApplicationUninstallerEntry>();

            var pfDirs = UninstallToolsGlobalConfig.GetProgramFilesDirectories(customProgramFiles);
            var dirsToSkip = GetDirectoriesToSkip(existingUninstallers, pfDirs).ToList();
            return ScanDirectory(directoryToScan, dirsToSkip);
        }
    }
}
