#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Xml;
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
        var budget = NewCatalog();
        ReadDirectory(budget, Path.Combine(root, "lib"), ReadPackage, results, report, token);
        return results;

        ApplicationUninstallerEntry? ReadPackage(DirectoryInfo folder)
        {
            if (folder.Name.Equals("chocolatey", StringComparison.OrdinalIgnoreCase) || Metadata(folder) is not { } path)
                return null;
            var name = RequireId(folder.Name);
            var record = new FileSnapshot(path);
            var metadata = LoadMetadata(path, name, budget);
            string? Field(string key) => metadata.GetValueOrDefault(key) is { Length: > 0 } text ? text : null;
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

    // Prefer the installed nuspec. Older packages may contain only a nupkg.
    // Open a single top-level manifest and never descend into an archive entry.
    private static Dictionary<string, string> LoadMetadata(string path, string name, ScanBudget budget)
    {
        using var stream = File.OpenRead(path);
        if (path.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
        {
            if (stream.Length > ManifestBytes) throw new InvalidDataException("Oversized package manifest.");
            budget.Count(stream.Length);
            return Parse(stream);
        }

        // Bound the container before the ZIP reader can materialize its central directory.
        if (stream.Length > 8 * ManifestBytes) throw new InvalidDataException("Oversized package archive.");
        budget.Count(stream.Length);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        if (archive.Entries.Count > 1024) throw new InvalidDataException("Too many package members.");
        ZipArchiveEntry? manifest = null;
        var expected = name + ".nuspec";
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.Equals(expected, StringComparison.OrdinalIgnoreCase)) continue;
            if (manifest != null) throw new InvalidDataException("Multiple package manifests.");
            manifest = entry;
        }
        if (manifest == null || manifest.Length is <= 0 or > ManifestBytes ||
            manifest.CompressedLength is <= 0 or > ManifestBytes || manifest.Length > 64 * manifest.CompressedLength)
            throw new InvalidDataException("Missing, oversized or excessively compressed package manifest.");

        budget.Count(manifest.Length);
        using var contents = manifest.Open();
        // Do not rely on lengths supplied by the ZIP header to limit the inflater.
        var data = new byte[(int)manifest.Length + 1];
        if (contents.ReadAtLeast(data, data.Length, throwOnEndOfStream: false) != data.Length - 1)
            throw new InvalidDataException("The manifest length differs from the ZIP header.");
        using var input = new MemoryStream(data, 0, data.Length - 1, writable: false);
        return Parse(input);
    }

    private static Dictionary<string, string> Parse(Stream input)
    {
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = ManifestBytes
        });
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "package")
            throw new InvalidDataException("Missing package root.");
        var ns = reader.NamespaceURI;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var found = false;
        var inside = false;
        while (!reader.EOF)
        {
            if (reader.Depth > 16) throw new InvalidDataException("Package metadata is too deeply nested.");
            if (reader.Depth == 1)
            {
                inside = reader.NodeType == XmlNodeType.Element && reader.LocalName == "metadata" && reader.NamespaceURI == ns;
                if (inside && found) throw new InvalidDataException("Duplicate package metadata.");
                found |= inside;
            }
            if (inside && reader.Depth == 2 && reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ns &&
                reader.LocalName is "id" or "version" or "title" or "summary" or "description" or "tags"
                    or "docsUrl" or "projectUrl" or "packageSourceUrl")
            {
                if (!fields.TryAdd(reader.LocalName, reader.ReadElementContentAsString().Trim()))
                    throw new InvalidDataException("Duplicate package metadata field.");
                continue;
            }
            reader.Read();
        }
        return fields;
    }
}
