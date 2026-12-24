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

namespace UninstallTools.Factory.InfoAdders
{
    public class AppExecutablesSearcher : IMissingInfoAdder
    {
        private static readonly string[] BinaryRoots = ["bin", "program", "client", "app", "win"];
        private static readonly string[] Architectures =
            ["arm64", "aarch64", "32", "64", "x32", "x64", "x86", "ia32", "ia64", "ia-32", "ia-64"];

        // A root already covers all its suffixes, including version and architecture.
        internal static bool IsBinaryDirectory(ReadOnlySpan<char> name)
        {
            if (name.IsEmpty) return false;
            if (name[0] is '-' or '_' or ' ' or '.')
                name = name[1..];
            else
                foreach (var root in BinaryRoots)
                    if (name.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;

            foreach (var architecture in Architectures)
                if (name.StartsWith(architecture, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.SortedExecutables)
        };

        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunFirst;

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.InstallLocation)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {









            if (!Directory.Exists(target.InstallLocation))
                return;

            var trimmedDispName = target.DisplayNameTrimmed;

            try
            {
                var results = ScanDirectory(new DirectoryInfo(target.InstallLocation));

                target.SortedExecutables = SortListExecutables(results.ExecutableFiles, trimmedDispName)
                    .Select(x => x.FullName).ToArray();
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        internal static ScanDirectoryResult ScanDirectory(DirectoryInfo directory, Action<Exception> reportError = null)
        {
            var results = new List<FileInfo>(directory.GetFiles("*.exe", SearchOption.TopDirectoryOnly));
            var binSubdirs = new List<DirectoryInfo>();
            var otherSubdirs = new List<DirectoryInfo>();
            var maybeSubdirs = new List<DirectoryInfo>();
            foreach (var subdir in directory.GetDirectories())
            {
                try
                {
                    var subName = subdir.Name;
                    if (IsBinaryDirectory(subName))
                    {
                        binSubdirs.Add(subdir);
                        results.AddRange(subdir.GetFiles("*.exe", SearchOption.TopDirectoryOnly));
                    }
                    else
                    {

                        if (subName.Length == 5 && subName[2].Equals('-')) continue;


                        if (subName.Length > 3)
                            otherSubdirs.Add(subdir);
                        else 
                            maybeSubdirs.Add(subdir);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    reportError?.Invoke(ex);
                }
            }

            if (results.Count == 0 && binSubdirs.Count == 0)
                otherSubdirs.AddRange(maybeSubdirs);


            results.RemoveAll(x => string.Equals(x.Name, "7z.exe", StringComparison.OrdinalIgnoreCase));

            return new ScanDirectoryResult(results, binSubdirs, otherSubdirs);
        }

        internal static IEnumerable<FileInfo> SortListExecutables(IEnumerable<FileInfo> targets, string targetString)
        {
            var reportInName = targetString.Contains("report", StringComparison.OrdinalIgnoreCase);
            var crashInName = targetString.Contains("crash", StringComparison.OrdinalIgnoreCase);
            int GetPenaltyPoints(FileInfo fileInfo)
            {
                var fileName = fileInfo.Name;
                if (fileName.Equals("uninstaller.exe", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("uninstall.exe", StringComparison.OrdinalIgnoreCase)
                    || fileName.Contains("unins00", StringComparison.OrdinalIgnoreCase))
                    return 20;
                if(!reportInName && fileName.Contains("report", StringComparison.OrdinalIgnoreCase))
                    return 10;
                if(!crashInName && fileName.Contains("crash", StringComparison.OrdinalIgnoreCase))
                    return 10;
                if (fileName.Contains("uninsta", StringComparison.OrdinalIgnoreCase))
                    return 4;
                if (fileName.Contains("unins", StringComparison.OrdinalIgnoreCase))
                    return 2;
                return 0;
            }

            return targets.Select(x => new { x, p = GetPenaltyPoints(x) })
                .OrderBy(x => Sift4.SimplestDistance(x.x.Name, targetString, 3) + x.p)
                .Select(x => x.x);
        }

        internal sealed class ScanDirectoryResult
        {
            public ScanDirectoryResult(ICollection<FileInfo> executableFiles,
                ICollection<DirectoryInfo> binSubdirs, ICollection<DirectoryInfo> otherSubdirs)
            {
                OtherSubdirs = otherSubdirs;
                ExecutableFiles = executableFiles;
                BinSubdirs = binSubdirs;
            }

            public ICollection<DirectoryInfo> BinSubdirs { get; }
            public ICollection<FileInfo> ExecutableFiles { get; }
            public ICollection<DirectoryInfo> OtherSubdirs { get; }
        }
    }
}