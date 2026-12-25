/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk.Finders
{
    public abstract class JunkCreatorBase : IJunkCreator
    {
        public virtual void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
            ArgumentNullException.ThrowIfNull(allUninstallers);
            _inventory = allUninstallers;
        }

        private ICollection<ApplicationUninstallerEntry>? _inventory;
        protected ICollection<ApplicationUninstallerEntry> AllUninstallers =>
            _inventory ?? throw new InvalidOperationException("Set up the scanner before scanning for leftovers.");

        protected IEnumerable<string> GetOtherInstallLocations(ApplicationUninstallerEntry target)
        {
            foreach (var app in AllUninstallers)
                if (app != target && app.InstallLocation is { Length: > 0 } location)
                    yield return location;
        }

        public abstract IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target);

        public abstract string CategoryName { get; }

        public static bool CheckIfDirIsStillUsed(string location, IEnumerable<string> otherInstallLocations)
        {
            var normalizedLocation = PathTools.NormalizeFilesystemPathForComparison(location);
            if (normalizedLocation == null) return true;
            return otherInstallLocations.Any(x =>
            {
                var other = PathTools.NormalizeFilesystemPathForComparison(x);
                return other == null || PathTools.ContainsNormalizedPath(normalizedLocation, other, true);
            });
        }

        private static readonly string FullWindowsDirectoryName = UninstallToolsGlobalConfig.WindowsDirectory;

        protected FileSystemJunk? GetJunkNodeFromLocation(IEnumerable<string> otherInstallLocations, string directory, ApplicationUninstallerEntry app)
        {
            try
            {
                if (PathTools.NormalizeFilesystemPathForComparison(directory) == null || Klocman.FileSystemGuard.HasLink(directory)) return null;
                var dirInfo = new DirectoryInfo(directory);
                if (dirInfo.Parent == null ||
                    PathTools.IsFilesystemPathInsideBasePath(FullWindowsDirectoryName, dirInfo.FullName, true) ||
                    (File.GetAttributes(dirInfo.FullName) & FileAttributes.Directory) == 0)
                    return null;

                var newNode = new FileSystemJunk(dirInfo, app, this);
                newNode.Confidence.Add(ConfidenceRecords.ExplicitConnection);

                if (CheckIfDirIsStillUsed(dirInfo.FullName, otherInstallLocations))
                    newNode.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);

                return newNode;
            }
            catch (DirectoryNotFoundException) { return null; }
            catch (FileNotFoundException) { return null; }
        }
    }
}
