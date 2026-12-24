/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public sealed partial class DirectoryFactory : IUninstallerFactory
    {
        private readonly IEnumerable<ApplicationUninstallerEntry> _existingUninstallerEntries;
        private readonly bool _autoDetectCustomProgramFiles;
        private readonly bool _autoDetectScanRemovable;
        private readonly string[] _customProgramFiles;

        public DirectoryFactory(IEnumerable<ApplicationUninstallerEntry> existing,
            bool autoDetectCustomProgramFiles, bool autoDetectScanRemovable, IEnumerable<string> customProgramFiles)
        {
            _existingUninstallerEntries = existing ?? throw new ArgumentNullException(nameof(existing));
            _autoDetectCustomProgramFiles = autoDetectCustomProgramFiles;
            _autoDetectScanRemovable = autoDetectScanRemovable;
            _customProgramFiles = customProgramFiles?.ToArray() ?? throw new ArgumentNullException(nameof(customProgramFiles));
        }

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
        {
            ArgumentNullException.ThrowIfNull(progressCallback);
            return GetUninstallerEntries(progressCallback, new PhysicalDriveMap());
        }

        internal IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            PhysicalDriveMap drives, Action<Exception>? reportError = null)
        {
            progressCallback(new ListGenerationProgress(0, -1, Localisation.Progress_DriveScan_Gathering));

            var existingUninstallers = _existingUninstallerEntries as IReadOnlyList<ApplicationUninstallerEntry> ?? _existingUninstallerEntries.ToList();

            var pfDirs = UninstallToolsGlobalConfig.GetProgramFilesDirectories(_customProgramFiles, reportError);
            var dirsToSkip = GetDirectoriesToSkip(existingUninstallers, pfDirs);

            var budget = ScanBudget.FileTree();
            var itemsToScan = GetDirectoriesToScan(existingUninstallers, pfDirs, budget, reportError)
                .Where(directory => !IsExcluded(directory, dirsToSkip)).ToList();
            var failures = new ConcurrentQueue<Exception>();
            var buckets = drives.Group(itemsToScan, directory => directory.Root.Name);
            var partitions = ThreadedWorkSpreader.Run(buckets, count => new List<ApplicationUninstallerEntry>(count),
                directory => directory.FullName, ScanFolder, progressCallback);
            foreach (var failure in failures) reportError?.Invoke(failure);

            // Scan roots can overlap. Coalesce identical directories once across workers,
            // never applications that merely share publisher, name or version metadata.
            return partitions.SelectMany(partition => partition)
                .DistinctBy(app => app.InstallLocation, StringComparer.OrdinalIgnoreCase).ToList();

            void ScanFolder(DirectoryInfo directory, List<ApplicationUninstallerEntry> entries)
            {
                if (!budget.Exhausted && !ShouldSkipDirectory(directory))
                    CreateFromDirectoryHelper(entries, directory, 0, dirsToSkip, budget, failures.Enqueue);
            }
        }

        private static readonly HashSet<string> ProgramRootNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Apps", "App", "Applications", "Programs", "Games", "Game", "Portable",
            "PortableApplications", "PortablePrograms", "PortableGames", "PortableApps", "LiberKey"
        };

        private Dictionary<string, DirectoryInfo>.ValueCollection GetDirectoriesToScan(IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<DirectoryInfo> pfDirs, ScanBudget budget, Action<Exception>? reportError)
        {
            var roots = new Dictionary<string, DirectoryInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in pfDirs) roots.TryAdd(root.FullName, root);
            if (_autoDetectCustomProgramFiles)
            {
                foreach (var extra in FindExtraPfDirectories(existingUninstallers)) roots.TryAdd(extra.FullName, extra);
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (budget.Exhausted) break;
                    try
                    {
                        // Do not probe a disconnected network drive for readiness.
                        var type = drive.DriveType;
                        if (type != DriveType.Fixed && !(_autoDetectScanRemovable && type == DriveType.Removable)) continue;
                        if (!drive.IsReady) continue;
                        foreach (var subdir in FileSystemGuard.Directories(drive.RootDirectory.FullName, budget))
                            if (ProgramRootNames.Contains(subdir.Name)) roots.TryAdd(subdir.FullName, subdir);
                    }
                    catch (Exception ex) when (ExternalFailure.Access(ex))
                    {
                        Trace.WriteLine(ex);
                        reportError?.Invoke(ex);
                    }
                }
            }

            var found = new Dictionary<string, DirectoryInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots.Values)
            {
                if (budget.Exhausted) break;
                try
                {
                    if (!WindowsCommands.IsDrivePath(root.FullName) || FileSystemGuard.HasLink(root.FullName)) continue;
                    foreach (var directory in FileSystemGuard.Directories(root.FullName, budget))
                        found.TryAdd(directory.FullName, directory);
                }
                catch (Exception ex) when (ExternalFailure.Access(ex))
                {
                    Trace.WriteLine(ex);
                    reportError?.Invoke(ex);
                }
            }
            return found.Values;
        }

        private static HashSet<string> GetDirectoriesToSkip(IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<DirectoryInfo> pfDirectories)
        {
            var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string? path)
            {
                if (PathTools.NormalizeFilesystemPathForComparison(path) is { } key) skipped.Add(key);
            }
            foreach (var entry in existingUninstallers)
            {
                Add(entry.InstallLocation);
                Add(entry.UninstallerLocation);
                if (string.IsNullOrEmpty(entry.DisplayIcon)) continue;
                var icon = ProcessStartCommand.TryParse(entry.DisplayIcon, out var command)
                    ? command.FileName : entry.DisplayIcon;
                Add(Path.GetDirectoryName(icon));
            }

            foreach (var root in pfDirectories)
            {
                var path = PathTools.NormalizeFilesystemPathForComparison(root.FullName);
                // A registered location must not exclude an entire configured scan root.
                skipped.RemoveWhere(skip => PathTools.ContainsNormalizedPath(skip, path, true));
            }
            return skipped;
        }

        private static HashSet<string> NormalizeExclusions(IEnumerable<string> paths) =>
            paths.Select(PathTools.NormalizeFilesystemPathForComparison).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

        private static bool IsExcluded(DirectoryInfo directory, HashSet<string> exclusions) =>
            PathTools.MatchesAnyAncestor(exclusions, directory.FullName);

        internal static IEnumerable<DirectoryInfo> FindExtraPfDirectories(IEnumerable<ApplicationUninstallerEntry> entries)
        {
            // Repeated registrations for one app are not evidence of a shared install root.
            var children = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parents = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                if (PathTools.NormalizeFilesystemPathForComparison(entry.InstallLocation) is not { } path ||
                    !WindowsCommands.IsDrivePath(path) || !children.Add(path)) continue;
                var parent = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(parent) || Path.GetDirectoryName(parent) == null) continue;
                parents[parent] = parents.GetValueOrDefault(parent) + 1;
            }

            foreach (var (path, count) in parents)
            {
                if (count < 2 || path.Split(Path.DirectorySeparatorChar).Contains("Common Files", StringComparer.OrdinalIgnoreCase))
                    continue;
                if (!UninstallToolsGlobalConfig.IsKnownFolder(path) && RemovalLocations.Default.Allows(path, true)
                    && Directory.Exists(path))
                    yield return new DirectoryInfo(path);
            }
        }

        private static void CreateFromDirectoryHelper(ICollection<ApplicationUninstallerEntry> results,
            DirectoryInfo directory, int level, HashSet<string> dirsToSkip, ScanBudget budget, Action<Exception>? reportError)
        {
            if (budget.Exhausted || level > 2 || (level > 0 && IsExcluded(directory, dirsToSkip)))
                return;

            ScanDirectoryResult result;

            try
            {
                result = ReadProgramDirectory(directory, budget, dirsToSkip);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                reportError?.Invoke(ex);
                return;
            }

            if (result.ExecutableFiles.Count > MaxOrphanExecutables)
                return;

            var anyFiles = result.ExecutableFiles.Count != 0;
            if (UninstallToolsGlobalConfig.IsKnownFolder(directory) || !anyFiles)
            {
                foreach (var dir in result.OtherSubdirs)
                    CreateFromDirectoryHelper(results, dir, level + 1, dirsToSkip, budget, reportError);
            }
            else
            {
                var entry = new ApplicationUninstallerEntry
                {
                    IsRegistered = false,
                    IsOrphaned = true,
                    InstallLocation = directory.FullName,
                    RawDisplayName = level > 0 && IsBinaryDirectory(directory.Name)
                        ? $"{directory.Parent?.Name} ({directory.Name})" : directory.Name,
                    Publisher = level > 0 ? directory.Parent?.Name : null
                };

                var sorted = SortListExecutables(result.ExecutableFiles, entry.DisplayNameTrimmed).ToArray();
                entry.SortedExecutables = sorted.Select(x => x.FullName).ToArray();

                entry.InstallDate = directory.CreationTime;

                var compareBestMatchFile = sorted[0];
                ExecutableAttributeExtractor.FillInformationFromFileAttribs(entry, compareBestMatchFile.FullName, false);

                results.Add(entry);
            }
        }

        internal static List<ApplicationUninstallerEntry> ScanDirectory(DirectoryInfo directory, ICollection<string> dirsToSkip,
            Action<Exception>? reportError = null)
        {
            ArgumentNullException.ThrowIfNull(directory);

            var exclusions = NormalizeExclusions(dirsToSkip);
            return IsExcluded(directory, exclusions) ? [] : ScanIncludedDirectory(directory, exclusions, reportError);
        }

        private static List<ApplicationUninstallerEntry> ScanIncludedDirectory(DirectoryInfo directory,
            HashSet<string> dirsToSkip, Action<Exception>? reportError)
        {
            var results = new List<ApplicationUninstallerEntry>();
            CreateFromDirectoryHelper(results, directory, 0, dirsToSkip, ScanBudget.FileTree(), reportError);

            return results;
        }

        internal static List<ApplicationUninstallerEntry> IndependentFolders(
            IList<ApplicationUninstallerEntry> candidates, IEnumerable<ApplicationUninstallerEntry> installed)
        {
            if (candidates.Count == 0) return [];
            var owners = new CleanupOwnership(installed);
            return candidates.Where(item => owners.HasExclusiveFolder(item) &&
                FolderRemoval.IsCandidate(item.InstallLocation)).ToList();
        }

        private static bool ShouldSkipDirectory(DirectoryInfo directory) =>
            UninstallToolsGlobalConfig.IsSystemDirectory(directory) ||
            directory.Name.StartsWith("Windows", StringComparison.OrdinalIgnoreCase);

        public static IEnumerable<ApplicationUninstallerEntry> TryCreateFromDirectory(
            DirectoryInfo directoryToScan, IEnumerable<ApplicationUninstallerEntry> existingUninstallers,
            IEnumerable<string> customProgramFiles)
        {
            ArgumentNullException.ThrowIfNull(directoryToScan);
            ArgumentNullException.ThrowIfNull(existingUninstallers);
            ArgumentNullException.ThrowIfNull(customProgramFiles);
            if (ShouldSkipDirectory(directoryToScan))
                return Enumerable.Empty<ApplicationUninstallerEntry>();

            var pfDirs = UninstallToolsGlobalConfig.GetProgramFilesDirectories(customProgramFiles);
            var known = existingUninstallers as IReadOnlyList<ApplicationUninstallerEntry> ?? existingUninstallers.ToList();
            var dirsToSkip = GetDirectoriesToSkip(known, pfDirs);
            return IsExcluded(directoryToScan, dirsToSkip) ? [] :
                IndependentFolders(ScanIncludedDirectory(directoryToScan, dirsToSkip, null), known);
        }
    }
}
