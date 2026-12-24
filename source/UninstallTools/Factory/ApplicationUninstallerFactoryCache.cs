#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Klocman;
using Klocman.IO;
using Klocman.Tools;

namespace UninstallTools.Factory;

// No cached value can supply a command, product code, path or ownership decision.
// Location and version are identity checks only. Both must match the fresh inventory.
internal readonly record struct CacheKey(string Id, string? Location, string? Version)
{
    internal static CacheKey? For(ApplicationUninstallerEntry entry) =>
        entry.GetCacheId() is { Length: > 0 } id ? new(id, entry.InstallLocation, entry.DisplayVersion) : null;
}

internal sealed record DisplayMetadata(CacheKey Key, long Kilobytes, DateTime InstallDate, byte[]? Icon);

[JsonSerializable(typeof(DisplayMetadata[]))]
internal sealed partial class DisplayCacheJson : JsonSerializerContext;

public sealed class ApplicationUninstallerFactoryCache(string filename) : IApplicationInfoCache
{
    private const int MaxBytes = 32 * 1024 * 1024;
    private readonly Lock _sync = new();
    private bool _retired;
    private Dictionary<CacheKey, DisplayMetadata> _cache = [];
    internal bool SerializeIcons { get; init; }

    public bool TryApply(ApplicationUninstallerEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (CacheKey.For(entry) is not { } key) return false;
        lock (_sync)
        {
            if (_retired || !_cache.TryGetValue(key, out var value)) return false;
            if (entry.EstimatedSize == FileSize.Empty && value.Kilobytes is > 0 and <= long.MaxValue / 1024)
                entry.EstimatedSize = new FileSize(value.Kilobytes);
            if (entry.InstallDate == default) entry.InstallDate = value.InstallDate;
            if (SerializeIcons && entry.IconBitmap == null && value.Icon is { Length: > 0 } bytes)
            {
                try
                {
                    using var stream = new MemoryStream(bytes, writable: false);
                    entry.IconBitmap = new Icon(stream);
                }
                catch (Exception ex) when (ExternalFailure.Path(ex) || ex is System.Runtime.InteropServices.ExternalException)
                {
                    Trace.WriteLine(ex);
                }
            }
            return true;
        }
    }

    public void Read()
    {
        lock (_sync)
        {
            if (_retired) return;
            _cache.Clear();
            using var file = File.OpenRead(filename);
            if (file.Length > MaxBytes) return;
            try
            {
                var rows = JsonSerializer.Deserialize(file, DisplayCacheJson.Default.DisplayMetadataArray);
                if (rows != null) _cache = Index(rows);
            }
            catch (JsonException ex)
            {
                // The next inventory can repopulate the cache.
                Trace.WriteLine(ex);
            }
        }
    }

    public void Save(IEnumerable<ApplicationUninstallerEntry> inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        lock (_sync)
        {
            if (_retired) return;
            Write(Index(Snapshot(inventory)));
        }
    }

    // Merge into the current snapshot, never replay an old inventory. A clear
    // retires the instance and a refresh cancels its outstanding measurements.
    internal void SaveMeasuredSizes(Dictionary<CacheKey, long> sizes, CancellationToken token)
    {
        if (sizes.Count == 0) return;
        lock (_sync)
        {
            if (_retired || token.IsCancellationRequested) return;
            Dictionary<CacheKey, DisplayMetadata>? next = null;
            foreach (var (key, kb) in sizes)
            {
                if (kb <= 0 || !_cache.TryGetValue(key, out var row) || row.Kilobytes > 0) continue;
                next ??= new(_cache);
                next[key] = row with { Kilobytes = kb };
            }
            if (next != null && !token.IsCancellationRequested) Write(next);
        }
    }

    private void Write(Dictionary<CacheKey, DisplayMetadata> next)
    {
        LocalFile.Replace(filename, file =>
        {
            JsonSerializer.Serialize(file, [.. next.Values], DisplayCacheJson.Default.DisplayMetadataArray);
            if (file.Length > MaxBytes) throw new IOException("Application metadata exceeds the cache size limit.");
        });
        _cache = next;
    }

    private IEnumerable<DisplayMetadata> Snapshot(IEnumerable<ApplicationUninstallerEntry> inventory)
    {
        foreach (var entry in inventory)
        {
            if (CacheKey.For(entry) is not { } key) continue;
            var icon = SerializeIcons && entry.IconBitmap != null ? DrawingTools.SerializeIcon(entry.IconBitmap) : null;
            yield return new DisplayMetadata(key, entry.EstimatedSize.GetKbSize(), entry.InstallDate, icon);
        }
    }

    private static Dictionary<CacheKey, DisplayMetadata> Index(IEnumerable<DisplayMetadata> rows)
    {
        var index = new Dictionary<CacheKey, DisplayMetadata>();
        var duplicates = new HashSet<CacheKey>();
        foreach (var row in rows)
        {
            if (row == null || string.IsNullOrEmpty(row.Key.Id)) continue;
            if (!index.TryAdd(row.Key, row)) duplicates.Add(row.Key);
        }
        foreach (var key in duplicates) index.Remove(key);
        return index;
    }

    internal void Delete() => Clear(false);
    internal void RetireAndDelete() => Clear(true);

    private void Clear(bool retire)
    {
        lock (_sync)
        {
            if (_retired) return;
            _retired = retire;
            _cache.Clear();
            File.Delete(filename);
        }
    }
}
