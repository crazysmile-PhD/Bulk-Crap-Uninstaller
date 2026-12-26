using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class UpdaterFiles
{
    // electron-updater's DownloadedUpdateHelper records the file name and SHA-512
    // of a staged download. Require both, plus the registered product and publisher.
    internal static string? Pending(string info, ApplicationUninstallerEntry app)
    {
        if (!Safe(info) || new FileInfo(info).Length > 8192) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(info), Strict);
            var obj = doc.RootElement;
            if (obj.ValueKind != JsonValueKind.Object ||
                obj.EnumerateObject().Any(p => p.Name is not ("fileName" or "sha512" or "isAdminRightsRequired")) ||
                !obj.TryGetProperty("fileName", out var file) || file.ValueKind != JsonValueKind.String ||
                file.GetString() is not { Length: > 4 and < 256 } leaf || Path.GetFileName(leaf) != leaf ||
                !leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || leaf.Contains(':', StringComparison.Ordinal) ||
                !obj.TryGetProperty("sha512", out var checksum) || checksum.ValueKind != JsonValueKind.String ||
                checksum.GetString() is not { Length: 88 } digest ||
                obj.TryGetProperty("isAdminRightsRequired", out var admin) && admin.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;

            var package = Path.Combine(Path.GetDirectoryName(info)!, leaf);
            if (!Safe(package) || !InstallerIdentity.MatchesProduct(package, app)) return null;
            using var stream = File.OpenRead(package);
            return Convert.ToBase64String(SHA512.HashData(stream)) == digest ? package : null;
        }
        catch (JsonException) { return null; }
    }

    // A v2 single-file block map has one length and one block digest per chunk.
    // Match it to a verified package in the same folder and bound the decompressed metadata.
    internal static bool BlockMap(string path, long size)
    {
        if (!Safe(path) || new FileInfo(path).Length > 2 * 1024 * 1024) return false;
        try
        {
            using var input = File.OpenRead(path);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            const int limit = 4 * 1024 * 1024;
            var data = new byte[limit + 1];
            var count = gzip.ReadAtLeast(data, data.Length, false);
            if (count > limit) return false;
            using var doc = JsonDocument.Parse(data.AsMemory(0, count), Strict);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() != 2 ||
                !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String ||
                version.GetString() != "2" || !root.TryGetProperty("files", out var files) ||
                files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != 1) return false;
            var file = files[0];
            if (file.ValueKind != JsonValueKind.Object || file.GetPropertyCount() != 4 ||
                !file.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || name.GetString() != "file" ||
                !file.TryGetProperty("offset", out var offset) || !offset.TryGetInt32(out var start) || start != 0 ||
                !file.TryGetProperty("sizes", out var sizes) || !file.TryGetProperty("checksums", out var hashes) ||
                sizes.ValueKind != JsonValueKind.Array || hashes.ValueKind != JsonValueKind.Array ||
                sizes.GetArrayLength() == 0 || sizes.GetArrayLength() != hashes.GetArrayLength()) return false;
            long bytes = 0;
            foreach (var part in sizes.EnumerateArray())
            {
                if (!part.TryGetInt32(out var length) || length <= 0) return false;
                bytes += length;
            }
            if (bytes != size) return false;
            Span<byte> hash = stackalloc byte[18];
            foreach (var item in hashes.EnumerateArray())
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: 24 } value ||
                    !Convert.TryFromBase64String(value, hash, out var written) || written != hash.Length) return false;
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException) { return false; }
    }

    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 8, AllowDuplicateProperties = false };

    private static bool Safe(string path) => File.Exists(path) && !FileSystemGuard.HasLink(path) &&
        FileSystemGuard.IsCanonicalPath(path) && RemovalLocations.Default.Allows(path, false) &&
        !RecoveryData.IsProtectedPath(path);
}
