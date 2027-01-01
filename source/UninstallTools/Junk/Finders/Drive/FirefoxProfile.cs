using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Junk.Finders.Drive;

internal static class FirefoxProfile
{
    private const string RemoteSettings = @"storage\permanent\chrome\idb\3870112724rsegmnoittet-es.sqlite";
    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    private const int MaxRegistryBytes = 4 * 1024 * 1024;

    // One snapshot per profile. The digest binds every package to the exact registration
    // (including id, path, version and signed state) that passed the scanner's checks.
    internal sealed class ExtensionRegistry(string path, FileSystemGuard.Identity identity, byte[] digest)
    {
        internal bool Matches()
        {
            if (!Eligible(path, MaxRegistryBytes)) return false;
            using var held = File.OpenRead(path);
            return held.Length is > 0 and <= MaxRegistryBytes && ChromiumCodeCache.SingleLink(held) &&
                   FileSystemGuard.ReadIdentity(path, false) == identity &&
                   digest.AsSpan().SequenceEqual(SHA256.HashData(held));
        }
    }

    internal static IEnumerable<(string Path, string Config, byte[] Digest, ExtensionRegistry? Registry, bool Ambiguous)> Find(
        string install, string local, string roaming, ScanBudget budget)
    {
        var profiles = Path.Combine(roaming, @"Mozilla\Firefox\Profiles");
        if (!Directory.Exists(profiles) || FileSystemGuard.HasLink(profiles)) yield break;
        foreach (var profile in FileSystemGuard.Directories(profiles, budget))
        {
            var root = profile.FullName;
            var config = Path.Combine(root, "compatibility.ini");
            if (!FirefoxCache.Owned(config, install) || !Idle(root)) continue;
            foreach (var file in Files(root, budget)) yield return (file.Path, config, file.Digest, null, false);

            var registry = Path.Combine(root, "extensions.json");
            if (Eligible(registry, MaxRegistryBytes))
                foreach (var file in Extensions(registry, root, budget))
                    yield return (file.Path, config, file.Digest, file.Registry, file.Ambiguous);
        }
    }

    internal static bool Ready(string config, string install, string path, ExtensionRegistry? registry = null) =>
        FirefoxCache.Owned(config, install) && Idle(Path.GetDirectoryName(config)!) &&
        (!path.EndsWith(".xpi", StringComparison.OrdinalIgnoreCase) || registry?.Matches() == true) &&
        (!path.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase) || NoWrites(path));

    private static bool Idle(string root)
    {
        var path = Path.Combine(root, "parent.lock");
        if (FileSystemGuard.HasLink(path)) return false;
        try
        {
            using var handle = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return handle.Length == 0;
        }
        catch (FileNotFoundException) { return true; }
        catch (Exception ex) when (ExternalFailure.Path(ex)) { return false; }
    }

    private static bool NoWrites(string db)
    {
        foreach (var suffix in new[] { "-wal", "-journal", "-shm" })
        {
            var path = db + suffix;
            if (FileSystemGuard.HasLink(path)) return false;
            try
            {
                using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                if (suffix != "-shm" && file.Length != 0) return false;
            }
            catch (FileNotFoundException) { }
            catch (Exception ex) when (ExternalFailure.Path(ex)) { return false; }
        }
        return true;
    }

    private static bool Eligible(string path, long max) =>
        File.Exists(path) && !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path) &&
        RemovalLocations.Default.Allows(path, false) && !RecoveryData.IsProtectedPath(path) &&
        FileSystemGuard.ReadIdentity(path, false) is { Size: > 0 } id && id.Size <= (ulong)max;

    // Deny writes and replacement for the entire format check and digest calculation.
    private static byte[]? Validated(string path, long max, Func<string, bool> validate)
    {
        if (!Eligible(path, max)) return null;
        using var held = File.OpenRead(path);
        if (held.Length > max || !validate(path)) return null;
        return SHA256.HashData(held);
    }

    private static IEnumerable<(string Path, byte[] Digest)> Files(string root, ScanBudget budget)
    {
        var prefs = Path.Combine(root, "prefs.js");
        if (Validated(prefs, 2 * 1024 * 1024, Preferences) is { } prefDigest) yield return (prefs, prefDigest);

        // Keep places.sqlite (bookmarks and history together), form history, tab notes,
        // site storage, extension state, certificates, passwords and session restore.
        foreach (var name in new[] { "favicons.sqlite", "permissions.sqlite", "content-prefs.sqlite",
                     "protections.sqlite", RemoteSettings })
        {
            var db = Path.Combine(root, name);
            if (Validated(db, 128 * 1024 * 1024, p => NoWrites(p) && RecognizedDatabase(p, name)) is { } digest)
                yield return (db, digest);
        }

        var pings = Path.Combine(root, "saved-telemetry-pings");
        if (Directory.Exists(pings) && !FileSystemGuard.HasLink(pings))
        {
            foreach (var path in FileSystemGuard.Files(pings, false, budget, static (ref FileSystemEntry file) => file.ToFullPath()))
            {
                var id = Path.GetFileName(path);
                if (!Guid.TryParseExact(id, "D", out _) || !Eligible(path, 2 * 1024 * 1024)) continue;
                budget.Count(new FileInfo(path).Length);
                if (Validated(path, 2 * 1024 * 1024, p => Telemetry(p, id)) is { } digest)
                    yield return (path, digest);
            }
        }
    }

    private static bool Preferences(string path)
    {
        // Only Firefox's generated preference file, never a user.js override.
        using var input = File.OpenText(path);
        if (input.ReadLine() != "// Mozilla User Preferences" || input.ReadLine() is not { Length: 0 } ||
            input.ReadLine() != "// DO NOT EDIT THIS FILE.") return false;
        var count = 0;
        while (input.ReadLine() is { } line)
        {
            if (line.Length == 0 || (count == 0 && line.StartsWith("//", StringComparison.Ordinal))) continue;
            if (!line.StartsWith("user_pref(\"", StringComparison.Ordinal) || !line.EndsWith(");", StringComparison.Ordinal))
                return false;
            count++;
        }
        return count > 0;
    }

    private static bool Telemetry(string path, string id)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path), Strict);
            var ping = doc.RootElement;
            return Text(ping, "id") == id && Text(ping, "type") is "main" or "event" or "first-shutdown" or "new-profile" &&
                   ping.TryGetProperty("application", out var app) && Text(app, "name") == "Firefox" &&
                   ping.TryGetProperty("payload", out var data) && data.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException) { return false; }
    }

    private static string? Text(JsonElement row, string name) => row.ValueKind == JsonValueKind.Object &&
        row.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    private static List<(string Path, byte[] Digest, ExtensionRegistry Registry, bool Ambiguous)> Extensions(
        string registry, string root, ScanBudget budget)
    {
        List<(string Path, byte[] Digest, ExtensionRegistry Registry, bool Ambiguous)> result = [];
        try
        {
            using var held = File.OpenRead(registry);
            if (held.Length is <= 0 or > MaxRegistryBytes || !ChromiumCodeCache.SingleLink(held) ||
                FileSystemGuard.ReadIdentity(registry, false) is not { } identity) return [];
            var snapshot = new ExtensionRegistry(registry, identity, SHA256.HashData(held));
            held.Position = 0;
            using var doc = JsonDocument.Parse(held, Strict);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("addons", out var addons) || addons.ValueKind != JsonValueKind.Array) return [];
            foreach (var (path, claims, ambiguous) in RegisteredExtensions(root, addons))
            {
                if (!Eligible(path, 16 * 1024 * 1024)) continue;
                budget.Count(new FileInfo(path).Length);
                if (Validated(path, 16 * 1024 * 1024, p => PackagedExtension(p, claims)) is { } digest)
                    result.Add((path, digest, snapshot, ambiguous));
            }
        }
        catch (Exception ex) when (!budget.Exhausted && (ExternalFailure.Path(ex) || ex is JsonException or InvalidDataException))
        {
            return [];
        }
        return result;
    }

    // Only open paths derived from a profile id. A conflicting claim can require
    // confirmation, but must never supply the path we read or remove.
    private static IEnumerable<(string Path, HashSet<(string Id, string Version)> Claims, bool Ambiguous)>
        RegisteredExtensions(string root, JsonElement addons)
    {
        var packages = new Dictionary<string, HashSet<(string Id, string Version)>>(StringComparer.OrdinalIgnoreCase);
        var conflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var addOn in addons.EnumerateArray())
        {
            var claimed = Text(addOn, "path");
            var id = Text(addOn, "id");
            var path = Text(addOn, "location") == "app-profile" && id is { Length: > 0 and < 200 } &&
                       Path.GetFileName(id) == id && !id.Contains(':', StringComparison.Ordinal)
                ? Path.Combine(root, "extensions", id + ".xpi") : null;

            if (path != null && string.Equals(claimed, path, StringComparison.OrdinalIgnoreCase) &&
                Text(addOn, "type") == "extension" && Text(addOn, "version") is { } version &&
                addOn.TryGetProperty("signedState", out var signed) && signed.ValueKind == JsonValueKind.Number &&
                signed.TryGetInt32(out var state) && state == 2)
            {
                if (!packages.TryGetValue(path, out var claims)) packages.Add(path, claims = []);
                claims.Add((id!, version));
                continue;
            }

            if (path != null) conflicts.Add(path);
            if (PathTools.NormalizeFilesystemPathForComparison(claimed) is { } alias)
            {
                // Treat device-prefixed drive paths as conflicts only, never as trusted input.
                if (alias is ['/', '/', '?' or '.', '/', _, ':', '/', ..]) alias = alias[4..];
                conflicts.Add(alias.Replace('/', '\\'));
            }
        }

        foreach (var (path, claims) in packages)
            yield return (path, claims, claims.Count > 1 || conflicts.Contains(path));
    }

    private static bool PackagedExtension(string path, HashSet<(string Id, string Version)> claims)
    {
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count > 4096 || archive.GetEntry("META-INF/mozilla.rsa") is not { Length: > 0 } ||
            archive.GetEntry("META-INF/mozilla.sf") is not { Length: > 0 } ||
            archive.GetEntry("META-INF/manifest.mf") is not { Length: > 0 and <= 524288 } hashes ||
            archive.GetEntry("manifest.json") is not { Length: > 0 and <= 262144 } manifest) return false;
        using var json = JsonDocument.Parse(ReadEntry(manifest), Strict);
        var data = json.RootElement;
        if (Text(data, "version") is not { } version || !data.TryGetProperty("browser_specific_settings", out var settings) ||
            settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty("gecko", out var gecko) ||
            Text(gecko, "id") is not { } id || !claims.Contains((id, version))) return false;

        // Firefox's registry records the signed state. Also reject modified packages or
        // extra files that are absent from the installed JAR manifest.
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        var records = Encoding.UTF8.GetString(ReadEntry(hashes)).ReplaceLineEndings("\n")
            .Replace("\n ", "", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        if (records.Length < 2 || !records[0].StartsWith("Manifest-Version: 1.0", StringComparison.Ordinal)) return false;
        foreach (var record in records.AsSpan(1))
        {
            string? name = null, digest = null;
            foreach (var line in record.Split('\n'))
            {
                if (line.StartsWith("Name: ", StringComparison.Ordinal)) name = line[6..];
                if (line.StartsWith("SHA256-Digest: ", StringComparison.Ordinal)) digest = line[15..];
                if (line.StartsWith("SHA-256-Digest: ", StringComparison.Ordinal)) digest = line[16..];
            }
            if (name == null || digest == null || !expected.TryAdd(name, digest)) return false;
        }
        var remaining = 32L * 1024 * 1024;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            if (!seen.Add(entry.FullName) || entry.Length > remaining) return false;
            remaining -= entry.Length;
            if (entry.FullName is "META-INF/mozilla.rsa" or "META-INF/mozilla.sf" or "META-INF/manifest.mf") continue;
            if (!expected.Remove(entry.FullName, out var hash) ||
                hash != Convert.ToBase64String(SHA256.HashData(ReadEntry(entry)))) return false;
        }
        return expected.Count == 0;

        static byte[] ReadEntry(ZipArchiveEntry entry)
        {
            using var input = entry.Open();
            var bytes = new byte[entry.Length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1) throw new InvalidDataException();
            return bytes;
        }
    }

    // Use immutable, read-only SQLite to avoid creating or changing WAL/SHM files.
    // Query only application-specific tables. Never write records into a user database.
    private static bool RecognizedDatabase(string path, string name)
    {
        var sql = name switch
        {
            "favicons.sqlite" => Schema("'moz_icons','moz_icons_to_pages','moz_pages_w_icons'", 3),
            "permissions.sqlite" => Schema("'moz_perms','moz_hosts','moz_origin_interactions'", 3),
            "content-prefs.sqlite" => Schema("'groups','settings','prefs'", 3),
            "protections.sqlite" => Schema("'events','tracker_hosts'", 2),
            // services/settings/IDBHelpers.sys.mjs creates exactly these four stores.
            RemoteSettings => "SELECT NOT EXISTS (SELECT 1 FROM sqlite_master WHERE type IN ('table','view') AND " +
                "name NOT IN ('database','object_store','object_store_index','object_data','index_data','unique_index_data'," +
                "'file','sqlite_sequence','sqlite_stat1','sqlite_stat4')) AND " +
                "(SELECT count(*) FROM database)=1 AND (SELECT name FROM database LIMIT 1)='remote-settings' AND " +
                "(SELECT count(*) FROM object_store)=4 AND " +
                "(SELECT count(*) FROM object_store WHERE name IN ('records','timestamps','collections','attachments'))=4",
            _ => null
        };
        if (sql == null) return false;
        static string Schema(string tables, int count) => FormattableString.Invariant(
            $"SELECT count(*)={count} AND sum(name IN ({tables}))={count} FROM sqlite_master WHERE type IN ('table','view') AND name NOT IN ('sqlite_sequence','sqlite_stat1','sqlite_stat4')");
        try
        {
            using var input = File.OpenRead(path);
            Span<byte> signature = stackalloc byte[16];
            if (input.Read(signature) != signature.Length || !signature.SequenceEqual("SQLite format 3\0"u8)) return false;
            var uri = new Uri(path).AbsoluteUri + "?immutable=1&mode=ro";
            const int readOnlyUri = 0x01 | 0x40;
            var code = sqlite3_open_v2(Encoding.UTF8.GetBytes(uri + '\0'), out var db, readOnlyUri, IntPtr.Zero);
            try
            {
                if (code != 0) return false;
                var statement = Encoding.UTF8.GetBytes(sql + '\0');
                if (sqlite3_prepare_v2(db, statement, statement.Length, out var query, IntPtr.Zero) != 0) return false;
                try { return sqlite3_step(query) == 100 && sqlite3_column_int(query, 0) == 1; }
                finally { _ = sqlite3_finalize(query); }
            }
            finally { if (db != IntPtr.Zero) _ = sqlite3_close(db); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or UriFormatException)
        {
            return false;
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr query, IntPtr tail);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_step(IntPtr query);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_column_int(IntPtr query, int column);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_finalize(IntPtr query);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winsqlite3.dll", ExactSpelling = true)]
    private static extern int sqlite3_close(IntPtr db);
}
