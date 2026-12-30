using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class CodeExtensions
{
    private const int MaxJson = 2 * 1024 * 1024;
    private const int MaxFile = 128 * 1024 * 1024;
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    // Stable VS Code uses a per-user installation directory that multiple profiles can share.
    // Never treat the whole directory as disposable. Only compare registered, unshared
    // installations with the specific Marketplace package that is still on disk.
    internal static IEnumerable<(string Path, byte[] Digest, Func<bool> Ready)> Find(string profile, string home, ScanBudget budget)
    {
        if (!Path.IsPathFullyQualified(profile) || !Path.IsPathFullyQualified(home) || budget.Exhausted) return [];
        var packages = Path.Combine(profile, "CachedExtensionVSIXs");
        var root = Path.Combine(home, @".vscode\extensions");
        var registry = Path.Combine(root, "extensions.json");
        if (!SafeDirectory(packages) || !SafeDirectory(root) || !SafeFile(registry)) return [];
        try
        {
            var snapshots = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var installed = Registered(registry, budget, snapshots);
            foreach (var other in OtherRegistries(profile, budget))
                installed.ExceptWith(Registered(other, budget, snapshots));

            // The same evidence authorizes every installed file in this scan. Check it
            // again for each attempt without reopening or expanding the VSIX.
            Func<bool> ready = () => StillCurrent(profile, root, registry, snapshots);
            var files = new List<(string Path, byte[] Digest, Func<bool> Ready)>();
            long remaining = 1024L * 1024 * 1024;
            foreach (var name in installed)
            {
                var folder = Path.Combine(root, name);
                var package = Path.Combine(packages, name);
                if (!SafeDirectory(folder) || !SafeFile(package)) continue;
                using var input = File.OpenRead(package);
                if (!ChromiumCodeCache.SingleLink(input) || !CodeCacheFiles.IsPackage(package, budget)) continue;
                using var archive = new ZipArchive(input, ZipArchiveMode.Read);
                var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in archive.Entries)
                {
                    budget.Count(2L * entry.FullName.Length);
                    if (!entry.FullName.StartsWith("extension/", StringComparison.Ordinal) ||
                        entry.Name.Length == 0) continue;
                    var relative = entry.FullName["extension/".Length..];
                    if (relative.Length > 1024 || relative.AsSpan().ContainsAny(':', '\\', '\0') ||
                        relative.Split('/').Any(p => p.Length == 0 || p[^1] is '.' or ' ') ||
                        !entries.TryAdd(relative, entry)) throw new InvalidDataException();
                    if (entry.Length > MaxFile || (remaining -= entry.Length) < 0) throw new InvalidDataException();
                }
                foreach (var (relative, entry) in entries)
                {
                    var path = Path.Combine(folder, relative.Replace('/', '\\'));
                    if (VerifiedDigest(path, entry, relative == "package.json") is { } digest)
                        files.Add((path, digest, ready));
                }
            }
            return files;
        }
        catch (Exception ex) when (!budget.Exhausted &&
            (ExternalFailure.Deployment(ex) || ex is InvalidDataException or JsonException or OverflowException))
        {
            return [];
        }
    }

    private static bool SafeDirectory(string path) =>
        Directory.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) &&
        !RecoveryData.IsProtectedPath(path) && FolderRemoval.IsCandidate(path);

    private static bool SafeFile(string path) =>
        File.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) &&
        !RecoveryData.IsProtectedPath(path) && RemovalLocations.Default.Allows(path, directory: false);

    private static IEnumerable<string> OtherRegistries(string profile, ScanBudget budget)
    {
        var profiles = Path.Combine(profile, @"User\profiles");
        // Directory.Exists also returns false on access errors. Only absence means
        // that there are no other profiles to check.
        try { _ = File.GetAttributes(profiles); }
        catch (FileNotFoundException) { yield break; }
        catch (DirectoryNotFoundException) { yield break; }
        if (!SafeDirectory(profiles)) throw new InvalidDataException();
        foreach (var sibling in FileSystemGuard.Directories(profiles, budget, includeLinks: true))
        {
            if (!SafeDirectory(sibling.FullName)) throw new InvalidDataException();
            yield return Path.Combine(sibling.FullName, "extensions.json");
        }
    }

    private static bool StillCurrent(string profile, string root, string registry,
        Dictionary<string, byte[]> snapshots)
    {
        try
        {
            if (!SafeDirectory(profile) || !SafeDirectory(root)) return false;
            var budget = ScanBudget.FileTree();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in OtherRegistries(profile, budget).Prepend(registry))
            {
                if (!seen.Add(path) || !snapshots.TryGetValue(path, out var expected) || !SafeFile(path)) return false;
                using var stream = File.OpenRead(path);
                if (stream.Length is 0 or > MaxJson || !ChromiumCodeCache.SingleLink(stream)) return false;
                budget.Count(stream.Length);
                if (!expected.AsSpan().SequenceEqual(SHA256.HashData(stream))) return false;
            }
            return seen.Count == snapshots.Count;
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is InvalidDataException)
        {
            return false;
        }
    }

    // extensionsProfileScannerService.ts resolves relativeLocation under the extension root.
    private static HashSet<string> Registered(string path, ScanBudget budget, Dictionary<string, byte[]> snapshots)
    {
        if (!SafeFile(path)) throw new InvalidDataException();
        using var stream = File.OpenRead(path);
        if (stream.Length is 0 or > MaxJson || !ChromiumCodeCache.SingleLink(stream)) throw new InvalidDataException();
        budget.Count(stream.Length);
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        snapshots.Add(path, SHA256.HashData(bytes));
        using var doc = JsonDocument.Parse(bytes, Strict);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in doc.RootElement.EnumerateArray())
        {
            if (!record.TryGetProperty("identifier", out var identifier) ||
                !identifier.TryGetProperty("id", out var id) || id.GetString() is not { Length: > 0 } extension ||
                !record.TryGetProperty("version", out var value) || value.GetString() is not { Length: > 0 } version ||
                !record.TryGetProperty("relativeLocation", out var location) || location.GetString() is not { } name ||
                name.Length is 0 or > 240 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') ||
                name[^1] == '.' || !names.Add(name)) throw new InvalidDataException();
            var key = extension + "-" + version;
            if (!name.StartsWith(key, StringComparison.OrdinalIgnoreCase) ||
                name[key.Length..] is not ("" or "-win32-x64" or "-win32-arm64" or "-win32-ia32" or "-universal"))
                throw new InvalidDataException();
        }
        return names;
    }

    // Use the very bytes compared against the VSIX. A later edit must fail the
    // caller's digest check even if the name, size and timestamps stay unchanged.
    private static byte[]? VerifiedDigest(string path, ZipArchiveEntry entry, bool manifest)
    {
        try
        {
            if (!SafeFile(path)) return null;
            using var current = File.OpenRead(path);
            if (!ChromiumCodeCache.SingleLink(current) || current.Length > MaxFile) return null;
            using var original = entry.Open();
            if (manifest)
            {
                if (entry.Length is <= 0 or > MaxJson || current.Length is <= 0 or > MaxJson) return null;
                var bytes = new byte[(int)current.Length];
                current.ReadExactly(bytes);
                return SameManifest(original, entry.Length, bytes) ? SHA256.HashData(bytes) : null;
            }
            return current.Length == entry.Length ? MatchContent(original, current) : null;
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is InvalidDataException or JsonException)
        {
            // An inaccessible file or partially edited manifest only vetoes this file.
            return null;
        }
    }

    private static byte[]? MatchContent(Stream original, Stream current)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buffer = stackalloc byte[16384];
        long remaining = current.Length;
        while (remaining > 0)
        {
            var read = original.Read(buffer[..(int)Math.Min(remaining, buffer.Length)]);
            if (read == 0) return null;
            digest.AppendData(buffer[..read]);
            remaining -= read;
        }
        if (original.ReadByte() != -1) return null;
        var installed = SHA256.HashData(current);
        return digest.GetHashAndReset().AsSpan().SequenceEqual(installed) ? installed : null;
    }

    // VS Code serializes package.json again when adding its three ManifestMetadata fields.
    // Unknown fields, changed script definitions and user customizations are retained.
    private static bool SameManifest(Stream original, long length, byte[] current)
    {
        var bytes = new byte[(int)length];
        original.ReadExactly(bytes);
        if (original.ReadByte() != -1) return false;
        using var template = JsonDocument.Parse(bytes, Strict);
        using var installed = JsonDocument.Parse(current, Strict);
        var model = template.RootElement;
        var actual = installed.RootElement;
        if (JsonElement.DeepEquals(model, actual)) return true;
        if (model.TryGetProperty("__metadata", out _) || !actual.TryGetProperty("__metadata", out var meta) ||
            actual.GetPropertyCount() != model.GetPropertyCount() + 1) return false;
        foreach (var property in meta.EnumerateObject())
        {
            if (property.Name == "targetPlatform" &&
                property.Value.GetString() is "undefined" or "universal" or "win32-x64" or "win32-arm64" or "win32-ia32")
                continue;
            if (property.Name is "size" or "installedTimestamp" && property.Value.TryGetInt64(out var n) && n >= 0)
                continue;
            return false;
        }
        return model.EnumerateObject().All(p => actual.TryGetProperty(p.Name, out var other) &&
            JsonElement.DeepEquals(p.Value, other));
    }
}
