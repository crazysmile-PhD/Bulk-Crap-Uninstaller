using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Enumeration;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class CodeCacheFiles
{
    private const int MaxMetadata = 512 * 1024;
    private static readonly XNamespace Vsix = "http://schemas.microsoft.com/developer/vsx-schema/2011";

    internal static IEnumerable<string> Find(string profile, ScanBudget budget)
    {
        if (budget.Exhausted || !Path.IsPathFullyQualified(profile) || !SafeDirectory(profile)) yield break;
        var packages = Path.Combine(profile, "CachedExtensionVSIXs");
        if (SafeDirectory(packages))
        {
            foreach (var path in FileSystemGuard.Files(packages, false, budget,
                         static (ref FileSystemEntry file) => file.ToFullPath()))
                if (!FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) && IsPackage(path, budget))
                    yield return path;
        }

        // VS Code mainImpl.ts and electron-main/app.ts select CachedData/<commit>/chrome.
        var data = Path.Combine(profile, "CachedData");
        if (!SafeDirectory(data)) yield break;
        foreach (var dir in FileSystemGuard.Directories(data, budget))
        {
            if (dir.Name.Length != 40 || !dir.Name.All(char.IsAsciiHexDigit) || !SafeDirectory(dir.FullName)) continue;
            foreach (var file in ChromiumCodeCache.FindEditorCache(Path.Combine(dir.FullName, "chrome"), budget))
                yield return file;
        }
    }

    private static bool SafeDirectory(string path) =>
        Directory.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path);

    private static bool IsPackage(string path, ScanBudget budget)
    {
        // VS Code's ExtensionDownloader saves the lowercase ExtensionKey without a .vsix suffix.
        var name = Path.GetFileName(path);
        if (!name.Contains('.', StringComparison.Ordinal) || !name.Contains('-', StringComparison.Ordinal) ||
            name.EndsWith(".sigzip", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var input = File.OpenRead(path);
            if (!BoundedArchive(input, budget)) return false;
            using var archive = new ZipArchive(input, ZipArchiveMode.Read);
            var manifest = Metadata(archive, "extension.vsixmanifest", budget);
            var package = Metadata(archive, "extension/package.json", budget);
            if (manifest == null || package == null) return false;

            using var xml = new MemoryStream(manifest);
            using var reader = XmlReader.Create(xml, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxMetadata
            });
            var root = XElement.Load(reader);
            if (root.Name != Vsix + "PackageManifest" ||
                root.Elements(Vsix + "Metadata").SingleOrDefault()?.Elements(Vsix + "Identity").SingleOrDefault() is not { } identity)
                return false;
            using var json = JsonDocument.Parse(package, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var extension = json.RootElement;
            var id = (string?)identity.Attribute("Id");
            var publisher = (string?)identity.Attribute("Publisher");
            var version = (string?)identity.Attribute("Version");
            var platform = (string?)identity.Attribute("TargetPlatform");
            if (!Identifier(id) || !Identifier(publisher) ||
                !Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.Revision >= 0 ||
                parsed.ToString() != version || platform is not (null or "win32-x64" or "win32-arm64" or "win32-ia32" or "universal"))
                return false;
            var key = $"{publisher}.{id}-{version}" + (platform == null ? "" : "-" + platform);
            return name.Equals(key, StringComparison.OrdinalIgnoreCase) &&
                   Matches("name", id) && Matches("publisher", publisher) && Matches("version", version);

            bool Matches(string field, string? value) => extension.TryGetProperty(field, out var property) &&
                string.Equals(property.GetString(), value, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (!budget.Exhausted && (ExternalFailure.Deployment(ex) ||
                   ex is InvalidDataException or JsonException or XmlException or OverflowException))
        {
            return false;
        }
    }

    private static bool Identifier(string? value) => !string.IsNullOrEmpty(value) &&
        value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // Restrict the central directory before ZipArchive materializes entries. Skip ZIP64,
    // split archives and comments. The extension payload is never extracted or executed.
    private static bool BoundedArchive(FileStream stream, ScanBudget budget)
    {
        if (stream.Length is < 26 or > 512L * 1024 * 1024) return false;
        Span<byte> end = stackalloc byte[22];
        stream.ReadExactly(end[..4]);
        if (!end[..4].SequenceEqual("PK\x03\x04"u8)) return false;
        stream.Seek(-end.Length, SeekOrigin.End);
        stream.ReadExactly(end);
        if (!end[..8].SequenceEqual("PK\x05\x06\0\0\0\0"u8) || !end[8..10].SequenceEqual(end[10..12]) ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[10..]) is < 2 or > 25000 ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != 0) return false;
        var size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        if (size > 4 * 1024 * 1024 || BinaryPrimitives.ReadUInt32LittleEndian(end[16..]) != stream.Length - 22 - size)
            return false;
        budget.Count(size);
        stream.Position = 0;
        return true;
    }

    private static byte[]? Metadata(ZipArchive archive, string name, ScanBudget budget)
    {
        var entry = archive.Entries.SingleOrDefault(e => e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (entry == null || entry.FullName != name || entry.Length is < 1 or > MaxMetadata ||
            entry.CompressedLength is < 1 or > MaxMetadata) return null;
        budget.Count(entry.Length + entry.CompressedLength);
        using var stream = entry.Open();
        var bytes = new byte[(int)entry.Length];
        stream.ReadExactly(bytes);
        return stream.ReadByte() == -1 ? bytes : null;
    }
}
