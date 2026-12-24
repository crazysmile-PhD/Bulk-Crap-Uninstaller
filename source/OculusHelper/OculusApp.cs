/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using Klocman;

namespace OculusHelper
{
#nullable enable annotations
    internal class OculusApp : IHelperRecord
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

        static int IHelperRecord.FieldWidth => nameof(InstallLocation).Length;

        void IHelperRecord.WriteFields(HelperRecordWriter writer)
        {
            writer.Field(nameof(CanonicalName), CanonicalName);
            writer.Field(nameof(Version), Version);
            writer.Field(nameof(IsCore), IsCore);
            writer.Field(nameof(InstallLocation), InstallLocation);
            writer.Field(nameof(LaunchFile), LaunchFile);
            writer.Field(nameof(LibraryLocation), LibraryLocation);
            writer.Field(nameof(ManifestPath), ManifestPath);
        }
    }
#nullable restore annotations
}
