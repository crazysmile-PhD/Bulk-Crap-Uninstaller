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
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk
{
    public class ProgramFilesOrphans : IJunkSource
    {
        private string[] _otherInstallLocations;
        private string[] _otherNames;
        private string[] _otherPublishers;
        private List<DirectoryInfo> _programFilesDirectories;
        private readonly string[] _customProgramFiles;
        private readonly Action<Exception> _reportError;

        public ProgramFilesOrphans(IEnumerable<string> customProgramFiles) : this(customProgramFiles, null) { }

        public ProgramFilesOrphans(IEnumerable<string> customProgramFiles, Action<Exception> reportError)
        {
            _customProgramFiles = customProgramFiles?.ToArray() ?? throw new ArgumentNullException(nameof(customProgramFiles));
            _reportError = reportError;
        }

        public IEnumerable<IJunkResult> FindAllJunk() => FindAllJunk(_programFilesDirectories);

        internal IEnumerable<IJunkResult> FindAllJunk(IEnumerable<DirectoryInfo> roots,
            Func<DirectoryInfo, DirectoryInfo[]> getDirectories = null,
            Func<DirectoryInfo, SearchOption, FileInfo[]> getFiles = null)
        {
            var output = new List<FileSystemJunk>();
            getDirectories ??= directory => directory.GetDirectories();
            getFiles ??= (directory, option) => directory.GetFiles("*", FileSystemGuard.ScanOptions(option));

            foreach (var root in roots)
                FindJunkRecursively(output, root, 0, getDirectories, getFiles);

            return output;
        }

        private void FindJunkRecursively(ICollection<FileSystemJunk> returnList, DirectoryInfo parentDirectory, int level,
            Func<DirectoryInfo, DirectoryInfo[]> getDirectories, Func<DirectoryInfo, SearchOption, FileInfo[]> getFiles)
        {
            DirectoryInfo[] subDirectories;
            try
            {
                // Do not use DirectoryInfo.Attributes here: a directory removed
                // between root collection and scanning can appear as -1 and be
                // silently mistaken for a system directory.
                if (FileSystemGuard.HasLink(parentDirectory.FullName) ||
                    (File.GetAttributes(parentDirectory.FullName) & FileAttributes.System) == FileAttributes.System)
                    return;
                subDirectories = getDirectories(parentDirectory);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ReportScanError(parentDirectory, ex);
                return;
            }

            foreach (var subDirectory in subDirectories)
            {
                try
                {
                    var attributes = File.GetAttributes(subDirectory.FullName);
                    if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                        UninstallToolsGlobalConfig.IsSystemDirectory(subDirectory, attributes) ||
                        UninstallToolsGlobalConfig.IsKnownFolder(subDirectory))
                        continue;

                    var path = PathTools.NormalizeFilesystemPathForComparison(subDirectory.FullName);
                    if (path == null || _otherInstallLocations.Any(other =>
                            PathTools.SubPathIsInsideBasePath(other, path, false, true)))
                        continue;

                    // A publisher directory can contain both a live product and an abandoned sibling.
                    // Never offer the parent or enumerate the live product's files.
                    if (_otherInstallLocations.Any(other => PathTools.SubPathIsInsideBasePath(path, other, false, false)))
                    {
                        if (level < 1)
                            FindJunkRecursively(returnList, subDirectory, level + 1, getDirectories, getFiles);
                        continue;
                    }

                    var questionableDirName = subDirectory.Name.ContainsAny(UninstallToolsGlobalConfig.QuestionableDirectoryNames, StringComparison.CurrentCultureIgnoreCase);

                    var nameIsUsed = subDirectory.Name.ContainsAny(_otherNames, StringComparison.CurrentCultureIgnoreCase);

                    var allFiles = getFiles(subDirectory, SearchOption.AllDirectories);
                    var allFilesContainExe = allFiles.Any(x => WindowsTools.IsExectuable(x.Extension, false, true));
                    var immediateFiles = getFiles(subDirectory, SearchOption.TopDirectoryOnly);

                    ConfidenceRecord resultRecord;

                    if (immediateFiles.Any())
                    {


                        resultRecord = allFilesContainExe ? ConfidenceRecords.ExecutablesArePresent : ConfidenceRecords.FilesArePresent;
                    }
                    else if (!allFiles.Any())
                    {

                        resultRecord = ConfidenceRecords.IsEmptyFolder;
                    }
                    else
                    {

                        resultRecord = allFilesContainExe ? ConfidenceRecords.ExecutablesArePresent : ConfidenceRecords.FilesArePresent;

                        if (level < 1 && !questionableDirName && !nameIsUsed)
                        {
                            var before = returnList.Count;
                            FindJunkRecursively(returnList, subDirectory, level + 1, getDirectories, getFiles);
                            if (returnList.Count > before) continue;
                        }
                    }

                    if (resultRecord == null || FileSystemGuard.ContainsLink(subDirectory)) continue;

                    var newNode = new FileSystemJunk(subDirectory, null, this);
                    newNode.Confidence.Add(resultRecord);

                    if (subDirectory.Name.ContainsAny(_otherPublishers, StringComparison.CurrentCultureIgnoreCase))
                        newNode.Confidence.Add(ConfidenceRecords.PublisherIsStillUsed);

                    if (nameIsUsed)
                        newNode.Confidence.Add(ConfidenceRecords.ProgramNameIsStillUsed);

                    if (questionableDirName)
                        newNode.Confidence.Add(ConfidenceRecords.QuestionableDirectoryName);

                    if (allFiles.Length > 100)
                        newNode.Confidence.Add(ConfidenceRecords.ManyFilesArePresent);


                    newNode.Confidence.Add(level * -2);

                    if (!getDirectories(subDirectory).Any())
                        newNode.Confidence.Add(ConfidenceRecords.FolderHasNoSubdirectories);

                    returnList.Add(newNode);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    ReportScanError(subDirectory, ex);
                }
            }
        }

        private void ReportScanError(DirectoryInfo directory, Exception error)
        {
            var failure = new IOException($"Failed to scan directory {directory.FullName}: {error.Message}", error);
            Trace.WriteLine(failure);
            _reportError?.Invoke(failure);
        }

        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
            _programFilesDirectories = UninstallToolsGlobalConfig.GetProgramFilesDirectories(_customProgramFiles, _reportError);

            var applicationUninstallerEntries = allUninstallers as IList<ApplicationUninstallerEntry> ?? allUninstallers.ToList();

            _otherInstallLocations =
                applicationUninstallerEntries.SelectMany(x => new[] { x.InstallLocation, x.UninstallerLocation })
                    .Select(PathTools.NormalizeFilesystemPathForComparison)
                    .Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            _otherPublishers =
                applicationUninstallerEntries.Select(x => x.PublisherTrimmed).Where(x => x != null && x.Length > 3)
                    .Distinct().ToArray();
            _otherNames =
                applicationUninstallerEntries.Select(x => x.DisplayNameTrimmed).Where(x => x != null && x.Length > 3)
                    .Distinct().ToArray();
        }

        public string CategoryName => Localisation.Junk_ProgramFilesOrphans_GroupName;
    }
}
