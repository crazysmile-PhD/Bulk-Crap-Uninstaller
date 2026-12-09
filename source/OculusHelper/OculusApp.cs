/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace OculusHelper
{
#nullable enable annotations
    internal class OculusApp
    {
        public OculusApp(string canonicalName, string? version, bool? isCore, string installLocation, string? launchFile,
            string libraryLocation, string manifestPath)
        {
            CanonicalName = canonicalName;
            Version = version;
            IsCore = isCore;
            InstallLocation = installLocation;
            LaunchFile = launchFile;
            LibraryLocation = libraryLocation;
            ManifestPath = manifestPath;
        }

        public string CanonicalName { get; }
        public string? Version { get; }
        public bool? IsCore { get; }
        public string InstallLocation { get; }
        public string? LaunchFile { get; }
        public string LibraryLocation { get; }
        public string ManifestPath { get; }
    }
#nullable restore annotations
}
