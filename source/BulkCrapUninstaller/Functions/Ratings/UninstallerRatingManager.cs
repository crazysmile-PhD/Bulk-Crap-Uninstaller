#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Klocman;

namespace BulkCrapUninstaller.Functions.Ratings;

// Accessed by the UI thread. Save only on a deliberate edit, never on launch or exit.
internal sealed class UninstallerRatingManager
{
    private readonly string _path;
    private Dictionary<string, UninstallerRating> _ratings = new(StringComparer.Ordinal);

    internal UninstallerRatingManager(string directory)
    {
        _path = Path.Combine(directory, "Ratings.json");
        if (!File.Exists(_path)) return;
        using var file = File.OpenRead(_path);
        var entries = JsonSerializer.Deserialize<Dictionary<string, UninstallerRating>>(file);
        if (entries == null) throw new InvalidDataException("Missing application ratings.");
        foreach (var (key, value) in entries)
        {
            if (string.IsNullOrEmpty(key) || !IsRating(value))
                throw new InvalidDataException("Invalid application rating.");
            _ratings.Add(key, value);
        }
    }

    internal UninstallerRating GetRating(string? key) =>
        key != null && _ratings.TryGetValue(key, out var rating) ? rating : UninstallerRating.Unknown;

    private static bool IsRating(UninstallerRating value) =>
        value is UninstallerRating.Good or UninstallerRating.Neutral or UninstallerRating.Bad;

    internal void SetRatings(IEnumerable<string> keys, UninstallerRating rating)
    {
        if (!IsRating(rating)) throw new ArgumentOutOfRangeException(nameof(rating));
        var next = new Dictionary<string, UninstallerRating>(_ratings, StringComparer.Ordinal);
        var changed = false;
        foreach (var key in keys)
        {
            ArgumentException.ThrowIfNullOrEmpty(key);
            if (GetRating(key) == rating) continue;
            next[key] = rating;
            changed = true;
        }
        if (!changed) return;

        LocalFile.Replace(_path, file => JsonSerializer.Serialize(file, next));
        _ratings = next;
    }
}
