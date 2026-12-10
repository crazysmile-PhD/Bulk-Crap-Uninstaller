/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;

namespace OculusHelper
{
#nullable enable annotations
    internal static class OculusManager
    {
        private static IEnumerable<string>? _oculusLibraryLocations;
        private static readonly char[] PathSeparators = { '\\', '/' };
        private static readonly JsonDocumentOptions ManifestJsonOptions = new()
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        };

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
                        using var document = JsonDocument.Parse(File.ReadAllText(jsonFile), ManifestJsonOptions);
                        var json = document.RootElement;
                        if (json.ValueKind != JsonValueKind.Object) continue;

                        var name = ReadManifestValue(json, "canonicalName");
                        if (!IsSingleDirectoryName(name) ||
                            !string.Equals(Path.GetFileNameWithoutExtension(jsonFile), name, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var installLoc = Path.Combine(software, name);
                        if (!Directory.Exists(installLoc)) continue;

                        var launchFile = ReadManifestValue(json, "launchFile");
                        var executable = ResolveContainedLaunchPath(installLoc, launchFile);

                        apps.Add(new OculusApp(
                            name,
                            ReadManifestValue(json, "version"),
                            bool.TryParse(ReadManifestValue(json, "isCore"), out var isCore) ? isCore : null,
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

        private static string? ReadManifestValue(JsonElement json, string name)
        {
            // XElement.Element previously selected the first matching child.
            foreach (var property in json.EnumerateObject())
            {
                if (!property.NameEquals(name)) continue;
                return property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => property.Value.GetRawText(),
                    JsonValueKind.Null => string.Empty,
                    _ => null
                };
            }
            return null;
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
