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
            InstallationDirectory = FindSteamInstallationLocation() ??
                throw new IOException("Failed to detect your Steam installation. Launch Steam, exit it gracefully, and try again.");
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
                if (!Exists(vdfPath, directory: false)) continue;

                foreach (var line in File.ReadLines(vdfPath))
                {
                    if (!VdfText.TryReadPair(line, out var key, out var value)) continue;

                    // Older libraryfolders.vdf files used numeric keys for paths.
                    if (key.Equals("path", StringComparison.OrdinalIgnoreCase) || uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    {
                        if (Path.IsPathFullyQualified(value))
                            libraryLocations.Add(Path.Combine(value, "steamapps"));
                    }
                }
            }

            return libraryLocations.Distinct(StringComparer.OrdinalIgnoreCase).Where(path => Exists(path, directory: true));
        }

        // Missing libraries are optional. File.Exists and Directory.Exists also hide access and IO errors.
        private static bool Exists(string path, bool directory)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            if (((attributes & FileAttributes.Directory) != 0) != directory)
                throw new InvalidDataException($"Unexpected Steam path type: {path}");
            return true;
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
                        if (Exists(candidate, directory: false)) existingExecutable = candidate;
                    }
                    start = end;
                }
                if (existingExecutable != null) return existingExecutable;
            }

            return Misc.SeparateArgsFromCommand(command).Key;
        }

        internal static string? FindSteamInstallationLocation()
        {
            foreach (var keyPath in new[] { @"SOFTWARE\Valve\Steam", @"SOFTWARE\WOW6432Node\Valve\Steam" })
            {
                using (var key = Registry.LocalMachine.OpenSubKey(keyPath))
                {
                    if (key == null) continue;

                    var path = key.GetStringSafe(@"InstallPath");
                    if (!string.IsNullOrWhiteSpace(path) && Exists(path, directory: true))
                        return path;
                }
            }

            using var commandKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\steam\Shell\Open\Command");
            var command = commandKey?.GetStringSafe(null);
            if (string.IsNullOrWhiteSpace(command)) return null;
            var location = Path.GetDirectoryName(GetExecutableFromCommand(command));
            return !string.IsNullOrWhiteSpace(location) && Exists(location, directory: true) ? location : null;
        }
    }
}
