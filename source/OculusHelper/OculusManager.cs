/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace OculusHelper
{
#nullable enable annotations
    internal static class OculusManager
    {
        private static IEnumerable<string>? _oculusLibraryLocations;
        private static readonly char[] PathSeparators = { '\\', '/' };

        private static IEnumerable<string> OculusLibraryLocations =>
            _oculusLibraryLocations ?? (_oculusLibraryLocations = FindOculusLibraryLocations());

        private static IEnumerable<string> FindOculusLibraryLocations()
        {
            var libPaths = new List<string>();


            foreach (var softwareKey in new[]
                {@"SOFTWARE\Oculus VR, LLC\Oculus", @"SOFTWARE\WOW6432Node\Oculus VR, LLC\Oculus"})
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(softwareKey))
                    {
                        if (key != null)
                            if (key.GetValue("Base", null, RegistryValueOptions.None) is string path)
                                libPaths.Add(path);
                    }
                }
                catch (SystemException ex)
                {
                    Console.WriteLine(ex);
                }

            const string oculusLibPath = @"Software\Oculus VR, LLC\Oculus\Libraries";


            foreach (var userName in Registry.Users.GetSubKeyNames())
                try
                {
                    using (var key = Registry.Users.OpenSubKey(Path.Combine(userName, oculusLibPath), false))
                    {
                        if (key == null) continue;

                        foreach (var libKeyName in key.GetSubKeyNames())
                            using (var libKey = key.OpenSubKey(libKeyName))
                            {
                                if (libKey != null)
                                    if (libKey.GetValue("Path", null, RegistryValueOptions.None) is string path)
                                        libPaths.Add(path);
                            }
                    }
                }
                catch (SystemException ex)
                {
                    Console.WriteLine(ex);
                }

            return libPaths.Select(x => x.Trim())
                .Select(PathTools.ResolveVolumeIdToPath)
                .Where(Directory.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        public static IEnumerable<OculusApp> QueryOculusApps() => QueryOculusApps(OculusLibraryLocations);

        internal static IEnumerable<OculusApp> QueryOculusApps(IEnumerable<string> libraryLocations)
        {
            if (libraryLocations == null) throw new ArgumentNullException(nameof(libraryLocations));
            var apps = new List<OculusApp>();

            foreach (var lib in libraryLocations)
            {
                var software = Path.Combine(lib, "Software");

                var manifests = Path.Combine(lib, "Manifests");
                if (!Directory.Exists(manifests)) continue;

                var jsonFiles = Directory.GetFiles(manifests)
                    .Where(x => x.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
                foreach (var jsonFile in jsonFiles)
                {
                    if (!File.Exists(jsonFile)) continue;

                    try
                    {
                        var json = JsonConvert.DeserializeXNode(File.ReadAllText(jsonFile), "root")?.Root;
                        if (json == null) continue;

                        var name = json.Element("canonicalName")?.Value;
                        if (!IsSingleDirectoryName(name) ||
                            !string.Equals(Path.GetFileNameWithoutExtension(jsonFile), name, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var installLoc = Path.Combine(software, name);
                        if (!Directory.Exists(installLoc)) continue;

                        var launchFile = json.Element("launchFile")?.Value;
                        var executable = ResolveContainedLaunchPath(installLoc, launchFile);

                        apps.Add(new OculusApp(
                            name,
                            json.Element("version")?.Value,
                            bool.TryParse(json.Element("isCore")?.Value, out var isCore) ? isCore : null,
                            installLoc,
                            executable,
                            lib,
                            jsonFile));
                    }
                    catch (JsonException ex)
                    {
                        LogWriter.WriteExceptionToLog(ex);
                    }
                    catch (SystemException ex)
                    {
                        LogWriter.WriteExceptionToLog(ex);
                    }
                }
            }

            return apps;
        }

        internal static bool IsSingleDirectoryName([NotNullWhen(true)] string? name) =>
            !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            name == name.Trim() && !name.EndsWith('.', StringComparison.Ordinal) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        // This is lexical validation for metadata discovery, not proof of physical
        // identity and not authority to delete or move the returned object.
        internal static string? ResolveContainedLaunchPath(string? installLocation, string? launchFile)
        {
            if (string.IsNullOrWhiteSpace(installLocation) || !Path.IsPathFullyQualified(installLocation) ||
                string.IsNullOrWhiteSpace(launchFile) || Path.IsPathRooted(launchFile)) return null;
            var components = launchFile.Split(PathSeparators, StringSplitOptions.None);
            if (components.Any(component => !IsSingleDirectoryName(component))) return null;
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installLocation));
            var candidate = Path.GetFullPath(Path.Combine(root, launchFile));
            var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? candidate : null;
        }

    }
#nullable restore annotations
}
