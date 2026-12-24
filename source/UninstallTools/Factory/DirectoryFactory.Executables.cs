/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using Klocman;
using System.Linq;
using Klocman.Tools;

namespace UninstallTools.Factory
{
    // Only for a requested search for unregistered applications. Registered
    // applications have an identity already, regardless of their executable count.
    public sealed partial class DirectoryFactory
    {
        internal const int MaxOrphanExecutables = 40;
        private static readonly string[] BinaryRoots = ["bin", "binaries", "program", "client", "app", "application", "win", "windows"];
        private static readonly string[] Architectures =
            ["arm64", "aarch64", "32", "64", "x32", "x64", "x86", "ia32", "ia64", "ia-32", "ia-64"];

        // Accept architecture and numeric suffixes without claiming unrelated applications
        // such as Apple, Windows Terminal or WinMerge as the parent's binary folder.
        internal static bool IsBinaryDirectory(ReadOnlySpan<char> name)
        {
            if (name.IsEmpty) return false;
            foreach (var root in BinaryRoots)
            {
                if (!name.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                var suffix = name[root.Length..];
                if (suffix.IsEmpty) return true;
                while (!suffix.IsEmpty && (char.IsAsciiDigit(suffix[0]) || IsSeparator(suffix[0])))
                    suffix = suffix[1..];
                if (suffix.IsEmpty || IsArchitecture(suffix)) return true;
            }
            return IsArchitecture(IsSeparator(name[0]) ? name[1..] : name);

            static bool IsSeparator(char value) => value is '-' or '_' or ' ' or '.';

            static bool IsArchitecture(ReadOnlySpan<char> suffix)
            {
                if (suffix.Equals("x86-64", StringComparison.OrdinalIgnoreCase)) return true;
                foreach (var architecture in Architectures)
                    if (suffix.Equals(architecture, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        private static readonly EnumerationOptions TopLevel = FileSystemGuard.ScanOptions(SearchOption.TopDirectoryOnly);

        internal static ScanDirectoryResult ReadProgramDirectory(DirectoryInfo directory, ScanBudget budget,
            HashSet<string>? exclusions = null)
        {
            var result = new ScanDirectoryResult();
            if (!WindowsCommands.IsDrivePath(directory.FullName) || FileSystemGuard.HasLink(directory.FullName))
                return result;

            budget.EnterDirectory(0);
            var children = new FileSystemEnumerable<FileSystemInfo>(directory.FullName,
                static (ref FileSystemEntry entry) => entry.ToFileSystemInfo(), TopLevel)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                {
                    var include = entry.IsDirectory || entry.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    budget.Count(include ? 2L * (entry.Directory.Length + 1 + entry.FileName.Length) : 0);
                    return include;
                }
            };
            foreach (var item in children)
            {
                if (item is FileInfo file)
                {
                    Add(file);
                    if (result.ExecutableFiles.Count > MaxOrphanExecutables) break;
                    continue;
                }
                var subdir = (DirectoryInfo)item;
                if (exclusions != null && PathTools.MatchesAnyAncestor(exclusions, subdir.FullName)) continue;
                var name = subdir.Name;
                // Never claim a parent just because it contains a bin or app folder.
                if (name.Length != 5 || name[2] != '-') result.OtherSubdirs.Add(subdir);
            }

            return result;

            void Add(FileInfo candidate)
            {
                if (!candidate.Name.Equals("7z.exe", StringComparison.OrdinalIgnoreCase))
                    result.ExecutableFiles.Add(candidate);
            }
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

            return targets.OrderBy(file => Sift4.SimplestDistance(file.Name, targetString, 3) + GetPenaltyPoints(file));
        }

        internal sealed class ScanDirectoryResult
        {
            internal List<FileInfo> ExecutableFiles { get; } = [];
            internal List<DirectoryInfo> OtherSubdirs { get; } = [];
        }
    }
}
