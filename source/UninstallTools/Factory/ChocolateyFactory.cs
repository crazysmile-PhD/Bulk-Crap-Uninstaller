#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Klocman;
using UninstallTools.Properties;
using UninstallTools.Uninstaller;
using FileSnapshot = UninstallTools.Uninstaller.PackageRemoval.FileSnapshot;

namespace UninstallTools.Factory;

internal sealed class ChocolateyFactory : LocalPackageFactory
{
    public override string DisplayName => Localisation.Progress_AppStores_Chocolatey;

    internal override List<ApplicationUninstallerEntry> Scan(Action<Exception>? report, CancellationToken token) =>
        Read(PackageLocations.Chocolatey, report, token);

    internal static string Executable(string root)
    {
        var path = Path.Combine(root, "choco.exe");
        return File.Exists(path) ? path : Path.Combine(root, "bin", "choco.exe");
    }

    internal static string? Metadata(DirectoryInfo folder)
    {
        if (File.Exists(Path.Combine(folder.FullName, ".chocolateyPending"))) return null;
        var prefix = Path.Combine(folder.FullName, folder.Name);
        if (File.Exists(prefix + ".nuspec")) return prefix + ".nuspec";
        return File.Exists(prefix + ".nupkg") ? prefix + ".nupkg" : null;
    }

    internal static List<ApplicationUninstallerEntry> Read(string root, Action<Exception>? report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var executable = Executable(root);
        if (!File.Exists(executable)) return [];
        var manager = new FileSnapshot(executable);
        var results = new List<ApplicationUninstallerEntry>();
        ReadDirectory(Path.Combine(root, "lib"), ReadPackage, results, report, token);
        return results;

        ApplicationUninstallerEntry? ReadPackage(DirectoryInfo folder)
        {
            if (folder.Name.Equals("chocolatey", StringComparison.OrdinalIgnoreCase) || Metadata(folder) is not { } path)
                return null;
            var name = RequireId(folder.Name);
            var record = new FileSnapshot(path);
            var metadata = LoadMetadata(path, name);
            var ns = metadata.Name.Namespace;
            string? Field(string key) => metadata.Element(ns + key)?.Value.Trim() is { Length: > 0 } text ? text : null;
            if (!string.Equals(Field("id"), name, StringComparison.OrdinalIgnoreCase) || Field("version") is not { } version)
                throw new InvalidDataException("The package identifier or version is missing or inconsistent.");

            var package = new PackageRemoval(folder, manager, record);
            return new ApplicationUninstallerEntry
            {
                RawDisplayName = Field("title") ?? name,
                DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(version),
                UninstallerKind = UninstallerType.Chocolatey,
                CacheIdOverride = "Chocolatey:" + name,
                RatingId = "Choco " + name,
                Comment = Field("summary") ?? Field("description") ?? Field("tags"),
                WebsiteText = Field("docsUrl") ?? Field("projectUrl") ?? Field("packageSourceUrl"),
                InstallDate = File.GetLastWriteTime(path),
                Package = package,
                UninstallString = package.DisplayCommand
            };
        }
    }

    // Only read the root nuspec. Do not extract packages or interpret Chocolatey scripts.
    private static XElement LoadMetadata(string path, string name)
    {
        const int limit = 1024 * 1024;
        using var stream = File.OpenRead(path);
        if (path.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)) return Parse(stream);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = archive.GetEntry(name + ".nuspec");
        if (entry == null || entry.Length > limit) throw new InvalidDataException("Missing or oversized package manifest.");
        using var contents = entry.Open();
        return Parse(contents);

        static XElement Parse(Stream input)
        {
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit
            });
            var root = XElement.Load(reader);
            return root.Element(root.Name.Namespace + "metadata") ?? throw new InvalidDataException("Missing package metadata.");
        }
    }
}
