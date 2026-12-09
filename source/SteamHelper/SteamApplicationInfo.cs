/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SteamHelper
{
#nullable enable annotations
    internal class SteamApplicationInfo
    {
        private SteamApplicationInfo(int appId, string manifestPath, string uninstallString)
        {
            AppId = appId;
            ManifestPath = manifestPath;
            UninstallString = uninstallString;
        }

        public static SteamApplicationInfo? FromAppManifest(FileInfo manifestFile, DirectoryInfo containingAppsDir)
        {
            return TryGetManifestAppId(manifestFile.Name, out var appId)
                ? FromParams(appId, manifestFile, containingAppsDir, SteamInstallation.Instance.MainExecutableFilename)
                : null;
        }

        internal static bool TryGetManifestAppId(string fileName, out int appId)
        {
            const string prefix = "appmanifest_";
            const string suffix = ".acf";
            appId = 0;
            return fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                   fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                   fileName.Length > prefix.Length + suffix.Length &&
                   int.TryParse(fileName.AsSpan(prefix.Length, fileName.Length - prefix.Length - suffix.Length),
                       NumberStyles.None, CultureInfo.InvariantCulture, out appId) && appId > 0;
        }

        public static SteamApplicationInfo FromAppId(int appId)
        {
            var appIdStr = appId.ToString(CultureInfo.InvariantCulture);

            foreach (var steamAppsLocation in SteamInstallation.Instance.SteamAppsLocations)
            {
                var result = Directory.EnumerateFiles(steamAppsLocation, @"appmanifest_*.acf")
                    .FirstOrDefault(x => TryGetManifestAppId(Path.GetFileName(x), out var foundId) && foundId == appId);
                if (!string.IsNullOrEmpty(result))
                    return FromParams(appId, new FileInfo(result), new DirectoryInfo(steamAppsLocation),
                        SteamInstallation.Instance.MainExecutableFilename);
            }

            throw new ArgumentException("Could not find Steam App with the ID " + appIdStr);
        }

        internal static SteamApplicationInfo FromParams(int appId, FileInfo manifestFile, DirectoryInfo containingAppsDir, string steamExecutableFilename)
        {
            var appIdStr = appId.ToString(CultureInfo.InvariantCulture);
            var output = new SteamApplicationInfo(appId, manifestFile.FullName,
                $"\"{steamExecutableFilename}\" steam://uninstall/{appIdStr}");

            string? installDirName = null;
            foreach (var line in File.ReadLines(output.ManifestPath))
            {
                if (!VdfText.TryReadPair(line, out var key, out var value)) continue;
                if (key.Equals("name", StringComparison.OrdinalIgnoreCase)) output.Name ??= value;
                else if (key.Equals("SizeOnDisk", StringComparison.OrdinalIgnoreCase)) output.SizeOnDisk ??= value;
                else if (key.Equals("installdir", StringComparison.OrdinalIgnoreCase)) installDirName ??= value;
                if (output.Name != null && output.SizeOnDisk != null && installDirName != null) break;
            }
            if (IsSingleDirectoryName(installDirName))
            {
                var path = Path.Combine(containingAppsDir.FullName, "common", installDirName);
                if (Directory.Exists(path))
                    output.InstallDirectory = path;

                if (output.Name == null)
                    output.Name = installDirName;
            }

            output.DownloadDirectory = ExistingDirectory(Path.Combine(containingAppsDir.FullName, "downloading", appIdStr));
            var workshopDir = Path.Combine(containingAppsDir.FullName, "workshop");
            var workshopManifest = Path.Combine(workshopDir, $"appworkshop_{appIdStr}.acf");
            if (File.Exists(workshopManifest)) output.WorkshopManifestPath = workshopManifest;
            output.WorkshopDirectory = ExistingDirectory(Path.Combine(workshopDir, "content", appIdStr));

            return output;
        }

        private static string? ExistingDirectory(string path) => Directory.Exists(path) ? path : null;

        internal static bool IsSingleDirectoryName([NotNullWhen(true)] string? name) =>
            !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            name == name.Trim() && !name.EndsWith('.', StringComparison.Ordinal) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        public static string? GetManifestValue(string[] manifestStrings, string keyName)
        {
            var key = keyName.Trim().Trim('"');
            foreach (var line in manifestStrings)
            {
                if (!VdfText.TryReadPair(line, out var candidate, out var value) ||
                    !candidate.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                return value;
            }
            return null;
        }

        public int AppId { get; }
        public string? Name { get; private set; }
        public string? SizeOnDisk { get; private set; }
        public string UninstallString { get; }
        public string ManifestPath { get; }
        public string? InstallDirectory { get; private set; }
        public string? DownloadDirectory { get; private set; }
        public string? WorkshopManifestPath { get; private set; }
        public string? WorkshopDirectory { get; private set; }

        public void WriteTo(TextWriter wr)
        {
            foreach (var property in typeof(SteamApplicationInfo).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                wr.WriteLine("{0} - {1}", property.Name, property.GetValue(this, null) ?? "N/A");
        }
    }
#nullable restore annotations
}
