using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class ProfileSettings
{
    internal static string? Product(ApplicationUninstallerEntry app) =>
        (app.Publisher, app.DisplayNameTrimmed) switch
        {
            ("Obsidian", "Obsidian") => "obsidian",
            ("JGraph", "draw.io") => "draw.io",
            _ => null
        };

    internal static IEnumerable<(string Path, byte[] Digest)> Find(string profile, string product, ScanBudget budget)
    {
        var results = new List<(string, byte[])>();
        void Check(string name, Func<JsonElement, bool> recognized, bool trailingComma = false)
        {
            var path = Path.Combine(profile, name);
            if (!ProfileFile.Eligible(path)) return;
            try
            {
                using var input = File.OpenRead(path);
                if (input.Length is 0 or > 4 * 1024 * 1024 || !ChromiumCodeCache.SingleLink(input)) return;
                budget.Count(input.Length);
                using var json = JsonDocument.Parse(input, new JsonDocumentOptions
                {
                    AllowDuplicateProperties = false, AllowTrailingCommas = trailingComma, MaxDepth = 48
                });
                var root = json.RootElement;
                if (root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() == 0 || !recognized(root)) return;
                input.Position = 0;
                results.Add((path, SHA256.HashData(input)));
            }
            catch (Exception error) when (!budget.Exhausted && (error is JsonException || ExternalFailure.Path(error))) { }
        }

        Check("Preferences", Preferences);
        switch (product)
        {
            case "Code":
                Check(@"User\settings.json", EditorSettings, trailingComma: true);
                foreach (var kind in new[] { "builtin", "builtin.en", "user", "user.en" })
                    Check($@"CachedProfilesData\__default__profile__\extensions.{kind}.cache", ExtensionIndex);
                break;
            case "obsidian":
                Check("obsidian.json", VaultHistory);
                break;
            case "draw.io":
                Check("config.json", DiagramSettings);
                break;
        }
        return results;
    }

    // Never follow paths recorded in a preference file or a recent-documents list.
    private static bool VaultHistory(JsonElement root) =>
        root.GetPropertyCount() == 1 && root.TryGetProperty("vaults", out var vaults) &&
        vaults.ValueKind == JsonValueKind.Object && vaults.EnumerateObject().All(v =>
            v.Name.Length == 16 && v.Name.All(char.IsAsciiHexDigit) && v.Value.ValueKind == JsonValueKind.Object &&
            v.Value.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String &&
            Path.IsPathFullyQualified(path.GetString()!) && v.Value.TryGetProperty("ts", out var ts) &&
            ts.ValueKind == JsonValueKind.Number && ts.TryGetInt64(out _) &&
            v.Value.EnumerateObject().All(p => p.Name is "path" or "ts" ||
                p.Name == "open" && p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False));

    private static bool Preferences(JsonElement root) =>
        root.TryGetProperty("spellcheck", out var spelling) && spelling.ValueKind == JsonValueKind.Object &&
        spelling.TryGetProperty("dictionaries", out var dictionaries) &&
        dictionaries.ValueKind == JsonValueKind.Array && dictionaries.EnumerateArray().All(Language) &&
        spelling.EnumerateObject().All(p => p.Name == "dictionaries" || p.Name == "dictionary" && Language(p.Value)) &&
        root.EnumerateObject().All(p => p.Name == "spellcheck" || p.Name == "partition" &&
            p.Value.ValueKind == JsonValueKind.Object && p.Value.EnumerateObject().All(item =>
                item.Name == "per_host_zoom_levels" && item.Value.ValueKind == JsonValueKind.Object));

    private static bool Language(JsonElement item) => item.ValueKind == JsonValueKind.String &&
        item.GetString() is { Length: <= 40 } name && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // draw.io desktop stores the window geometry, update checks and an allowlist of
    // previously opened files here. Reject files containing templates or scratchpads.
    private static bool DiagramSettings(JsonElement root) =>
        root.TryGetProperty("lastWinSize", out _) && root.TryGetProperty("blessedPaths", out _) &&
        root.EnumerateObject().All(p => p.Name switch
        {
            "lastWinSize" => p.Value.ValueKind == JsonValueKind.String && p.Value.GetString()!.Split(',') is
                [var width, var height, var x, var y, "true" or "false", "true" or "false"] &&
                Integer(width) && Integer(height) && Integer(x) && Integer(y),
            "blessedPaths" or "allowedConfigPaths" => p.Value.ValueKind == JsonValueKind.Array &&
                p.Value.EnumerateArray().All(path => path.ValueKind == JsonValueKind.String &&
                    Path.IsPathFullyQualified(path.GetString()!)),
            "adaptiveColorsDefaultMigrated" => p.Value.ValueKind == JsonValueKind.String &&
                Version.TryParse(p.Value.GetString(), out _),
            "lastUpdateCheck" => p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out _),
            "blessedPathsNativeMigrated" or "blessedLibrariesLegacyMigrated" or "blessedPathsLegacyMigrated" or
                "allowedConfigPathsMigrated" => p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false
        });

    private static bool Integer(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

    private static bool EditorSettings(JsonElement root) => root.EnumerateObject().All(p =>
        p.Name.Split('.')[0] is "editor" or "workbench" or "terminal" or "window" or "files" or "explorer" or
            "search" or "git" or "extensions" or "security" or "update" or "telemetry" or "breadcrumbs" or "diffEditor" &&
        p.Name.IndexOf('.', StringComparison.Ordinal) > 0 && p.Name[^1] != '.' &&
        p.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') &&
        p.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False);

    private static bool ExtensionIndex(JsonElement root) =>
        root.GetPropertyCount() == 2 && root.TryGetProperty("input", out var input) &&
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty("productVersion", out _) &&
        input.TryGetProperty("productCommit", out var commit) && commit.ValueKind == JsonValueKind.String &&
        commit.GetString() is { Length: 40 } hash && hash.All(char.IsAsciiHexDigit) &&
        root.TryGetProperty("result", out var entries) && entries.ValueKind == JsonValueKind.Array &&
        entries.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object &&
            e.TryGetProperty("identifier", out _) && e.TryGetProperty("manifest", out _) && e.TryGetProperty("location", out _));
}
