/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Klocman.Extensions;
using Microsoft.Win32;

namespace Klocman.Tools
{
    public static class PathTools
    {
        private static Dictionary<string, string> _volumeIdLookup;

        private static readonly char[] PathTrimChars = {
            '\\',
            '/',
            '"',

            '\u0020',

            '\u00A0',

            '\u1680',

            '\u2000',

            '\u2001',

            '\u2002',

            '\u2003',

            '\u2004',

            '\u2005',

            '\u2006',

            '\u2007',

            '\u2008',

            '\u2009',

            '\u200A',

            '\u202F',

            '\u205F',

            '\u3000',


            '\u2028',


            '\u2029',


            '\u0009',

            '\u000A',

            '\u000B',

            '\u000C',

            '\u000D',

            '\u0085'
        };

        private static void PopulateVolumeIdLookup()
        {
            try
            {
                _volumeIdLookup = new Dictionary<string, string>();

                var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT * FROM Win32_Volume");

                foreach (var queryObj in searcher.Get().OfType<ManagementObject>())
                {
                    var id = (queryObj["DeviceID"] as string)?.TrimEnd('\\', '/');
                    var dl = queryObj["DriveLetter"] as string;

                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(dl))
                        continue;

                    _volumeIdLookup.Add(id, dl);
                }
            }
            catch (ManagementException e)
            {
                Console.WriteLine($@"An error occurred while querying for WMI data: {e.Message}");
            }
        }






        public static string ResolveVolumeIdToPath(string volumePath)
        {
            if (_volumeIdLookup == null)
                PopulateVolumeIdLookup();

            _volumeIdLookup.ForEach(x => volumePath = volumePath.Replace(x.Key, x.Value, StringComparison.OrdinalIgnoreCase));

            return volumePath;
        }






        public static string GetFullPathOfExecutable(string filename)
        {
            IEnumerable<string> paths = new[] { Environment.CurrentDirectory };
            var pathVariable = Environment.GetEnvironmentVariable("PATH");
            if (pathVariable != null) paths = paths.Concat(pathVariable.Split(';'));
            var combinations = paths.Select(x => Path.Combine(x, filename));
            return combinations.FirstOrDefault(File.Exists) ?? GetExecutablePathFromAppPaths(filename);
        }


        private static string GetExecutablePathFromAppPaths(string exename)
        {
            const string appPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths";
            var executableEntry = Path.Combine(appPaths, exename);
            using (var key = Registry.CurrentUser.OpenSubKey(executableEntry) ?? Registry.LocalMachine.OpenSubKey(executableEntry))
            {
                return key?.GetStringSafe(null);
            }
        }




        public static string GetDirectory(string fullPath)
        {
            var trimmed = fullPath.TrimEnd('"', ' ', '\\').TrimStart('"', ' ');
            if (trimmed.Contains('\\'))
            {
                var index = trimmed.LastIndexOf('\\');
                if (index < trimmed.Length)
                {
                    return trimmed.Substring(0, index);
                }
            }
            return string.Empty;
        }




        public static string GetName(string fullPath)
        {
            var trimmed = fullPath.TrimEnd('"', ' ', '\\');
            if (trimmed.Contains('\\'))
            {
                var index = trimmed.LastIndexOf('\\') + 1;
                if (index < trimmed.Length)
                {
                    return trimmed.Substring(index);
                }
            }
            return string.Empty;
        }







        public static string GetPathUpToLevel(string path, int maxLevel)
        {
            return GetPathUpToLevel(path, maxLevel, false);
        }








        public static string GetPathUpToLevel(string path, int maxLevel, bool containsFilename)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;

            string directory;
            try
            {
                directory = containsFilename ? Path.GetDirectoryName(path) : Path.GetFullPath(path);

                if (string.IsNullOrEmpty(directory))
                    return string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }

            var directoryParts = directory.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (directoryParts.Length >= 1)
            {
                var result = string.Empty;

                for (var i = 0; i < maxLevel + 1 && i < directoryParts.Length; i++)
                {
                    result = string.Concat(result, directoryParts[i], "\\");
                }

                return result;
            }
            return string.Empty;
        }


        public static DirectoryInfo GetWindowsDirectory()
        {
            try
            {
                var windowsDirectory = Environment.GetEnvironmentVariable("SystemRoot");
                if (windowsDirectory != null) return new DirectoryInfo(windowsDirectory);
            }
            catch
            {

            }
            try
            {
                var windowsDirectory = Environment.GetEnvironmentVariable("windir");
                if (windowsDirectory != null) return new DirectoryInfo(windowsDirectory);
            }
            catch
            {

            }
            return null;
        }




        public static string PathToNormalCase(string path)
        {
            var directoryParts = NormalizePath(path).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (directoryParts.Length < 1)
                return string.Empty;

            var result = string.Empty;

            for (var i = 0; i < directoryParts.Length; i++)
            {
                var part = directoryParts[i].ToLower();
                result = string.Concat(result, part.Substring(0, 1).ToUpperInvariant() + part.Substring(1), "\\");
            }

            return result;
        }

        public static bool PathsEqual(string path1, string path2)
        {
            if (string.IsNullOrEmpty(path1) || string.IsNullOrEmpty(path2))
                return false;

            try
            {
                path1 = path1.SafeNormalize().Trim(PathTrimChars);
                path2 = path2.SafeNormalize().Trim(PathTrimChars);
                return path1.Equals(path2, StringComparison.InvariantCultureIgnoreCase);
            }
            catch
            {

                return path1.Trim(PathTrimChars).Equals(path2.Trim(PathTrimChars), StringComparison.OrdinalIgnoreCase);
            }
        }





        public static string NormalizePath(string path1)
        {
            if (path1 == null) throw new ArgumentNullException(nameof(path1));
            return path1.SafeNormalize().Trim(PathTrimChars);
        }

        public static bool PathsEqual(FileSystemInfo path1, FileSystemInfo path2)
        {
            if (path1 == null || path2 == null)
                return false;

            return PathsEqual(path1.FullName, path2.FullName);
        }




        public static string SanitizeFileName(string name)
        {
            var invalidChars = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
            var invalidRegStr = string.Format(@"([{0}]*\.+$)|([{0}]+)", invalidChars);

            return Regex.Replace(name, invalidRegStr, "_");
        }




        public static string GenerousCombine(string path1, string path2)
        {
            if (path1 == null || path2 == null)
                throw new ArgumentNullException(path1 == null ? nameof(path1) : nameof(path2));

            path1 = NormalizePath(path1);
            path2 = NormalizePath(path2);

            if (path2.Length == 0) return path1;
            if (path1.Length == 0 || Path.IsPathRooted(path2)) return path2;

            return path1 + Path.DirectorySeparatorChar + path2;
        }




        public static IEnumerable<string> GetAllEnvironmentPaths()
        {
            var parts = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User)?.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries) ?? Enumerable.Empty<string>();
            parts = parts.Concat(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)?.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries) ?? Enumerable.Empty<string>());

            return parts.Where(x => !string.IsNullOrEmpty(x)).Select(NormalizePath).Select(Path.GetFullPath).DistinctBy(s => s.ToLower());
        }





#nullable enable annotations
        public static string? NormalizeFilesystemPathForComparison(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                path = path.Trim().Trim('"');
                if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
                // Resolve first. Trim only the end so a UNC path retains its server and share root.
                return Path.GetFullPath(path).SafeNormalize().TrimEnd(PathTrimChars).Replace('\\', '/');
            }
            catch (SystemException) { return null; }
        }

        public static bool IsFilesystemPathInsideBasePath(string? basePath, string? subPath, bool includeExactMatch)
        {
            return SubPathIsInsideBasePath(NormalizeFilesystemPathForComparison(basePath),
                NormalizeFilesystemPathForComparison(subPath), false, includeExactMatch);
        }

        public static bool SubPathIsInsideBasePath(string? basePath, string? subPath, bool normalizeFilesystemPath, bool includeExactMatch)
        {
            if (basePath == null) return false;
            basePath = NormalizePath(basePath).Replace('\\', '/');
            if (string.IsNullOrEmpty(basePath)) return false;
            if (normalizeFilesystemPath)
            {
                try { basePath = Path.GetFullPath(basePath).Replace('\\', '/'); }
                catch (SystemException) { }
            }

            if (subPath == null) return false;
            subPath = NormalizePath(subPath).Replace('\\', '/');
            if (string.IsNullOrEmpty(subPath)) return false;
            if (normalizeFilesystemPath)
            {
                try { subPath = Path.GetFullPath(subPath).Replace('\\', '/'); }
                catch (SystemException) { }
            }

            return subPath.StartsWith(basePath + '/', StringComparison.InvariantCultureIgnoreCase) || includeExactMatch && subPath.Equals(basePath, StringComparison.InvariantCultureIgnoreCase);
        }
#nullable restore annotations
    }
}
