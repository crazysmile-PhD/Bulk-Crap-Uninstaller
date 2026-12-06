/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Microsoft.Win32;

#nullable enable
namespace SteamHelper
{
    internal class SteamInstallation
    {
        private static SteamInstallation? _instance;
        private static readonly string[] LibraryFolderFiles = { @"config\libraryfolders.vdf", @"SteamApps\libraryfolders.vdf" };
        private IReadOnlyList<string>? _steamAppsLocations;

        private SteamInstallation()
        {
            InstallationDirectory = FindSteamInstallationLocation();
            MainExecutableFilename = Path.Combine(InstallationDirectory, "Steam.exe");
        }

        public static SteamInstallation Instance => _instance ??= new SteamInstallation();

        public string InstallationDirectory { get; }

        public IReadOnlyList<string> SteamAppsLocations => _steamAppsLocations ??= FindSteamAppsLocations(InstallationDirectory).ToList().AsReadOnly();

        public string MainExecutableFilename { get; }

        internal static IEnumerable<string> FindSteamAppsLocations(string installationDirectory)
        {
            var libraryLocations = new List<string> { Path.Combine(installationDirectory, @"SteamApps") };


            foreach (var vdfPath in LibraryFolderFiles.Select(x => Path.Combine(installationDirectory, x)))
            {
                if (!File.Exists(vdfPath)) continue;

                foreach (var line in File.ReadAllLines(vdfPath))
                {

                    var pieces = line.Split('\"').Where(p => !string.IsNullOrWhiteSpace(p.Trim())).ToList();
                    if (pieces.Count != 2) continue;

                    // Older libraryfolders.vdf files used numeric keys for paths.
                    if (pieces[0] == "path" || uint.TryParse(pieces[0], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    {
                        var libraryPath = pieces[1].Replace(@"\\", @"\", StringComparison.Ordinal);
                        if (Path.IsPathFullyQualified(libraryPath))
                            libraryLocations.Add(Path.Combine(libraryPath, "steamapps"));
                    }
                }
            }

            return libraryLocations.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists);
        }

        internal static string GetExecutableFromCommand(string command)
        {
            command = command.Trim();

            // Unquoted paths can contain the punctuation used to delimit arguments.
            // For this Steam-specific registry value, prefer an existing steam.exe
            // candidate and fall back to the original parser for other commands.
            if (command.Length == 0 || command[0] != '"')
            {
                const string executableName = "steam.exe";
                string? existingExecutable = null;
                var start = 0;
                while (start < command.Length)
                {
                    var index = command.IndexOf(executableName, start, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    var end = index + executableName.Length;
                    if ((end == command.Length || char.IsWhiteSpace(command[end]) || ",:;?-=".Contains(command[end], StringComparison.Ordinal)) &&
                        (index == 0 || command[index - 1] == '\\' || command[index - 1] == '/'))
                    {
                        var candidate = command.Substring(0, end);
                        if (File.Exists(candidate)) existingExecutable = candidate;
                    }
                    start = end;
                }
                if (existingExecutable != null) return existingExecutable;
            }

            return Misc.SeparateArgsFromCommand(command).Key;
        }

        private static string FindSteamInstallationLocation()
        {
            foreach (var keyPath in new[] { @"SOFTWARE\Valve\Steam", @"SOFTWARE\WOW6432Node\Valve\Steam" })
            {
                using (var key = Registry.LocalMachine.OpenSubKey(keyPath))
                {
                    if (key == null) continue;

                    var path = key.GetStringSafe(@"InstallPath");
                    if (path != null && Directory.Exists(path))
                        return path;
                }
            }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\steam\Shell\Open\Command"))
                {
                    var command = key?.GetStringSafe(null);
                    var path = string.IsNullOrWhiteSpace(command) ? null : Path.GetDirectoryName(GetExecutableFromCommand(command));

                    if (path != null && Directory.Exists(path))
                        return path;
                }
                throw new IOException();
            }
            catch (Exception ex)
            {
                throw new IOException(
                    "Failed to detect your Steam installation. Launch Steam, exit it gracefully, and try again.", ex);
            }
        }
    }
}
