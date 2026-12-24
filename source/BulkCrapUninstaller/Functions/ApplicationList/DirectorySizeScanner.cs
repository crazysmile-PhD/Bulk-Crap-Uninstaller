#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.IO;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstaller.Functions.ApplicationList;

internal sealed class DirectorySizeScanner(Action<Action> post,
    Action<IReadOnlyList<ApplicationUninstallerEntry>, int> report,
    Func<string, CancellationToken, FileSize?>? measure = null) : IDisposable
{
    private readonly record struct Result(ApplicationUninstallerEntry Entry, string? Location, CacheKey? Original, FileSize? Size);
    private readonly InventoryReader<Result> _reader = new("BCU directory sizes", post);

    internal void Scan(IEnumerable<ApplicationUninstallerEntry> rows, IApplicationInfoCache? cache)
    {
        var estimates = new Dictionary<CacheKey, long>();
        _reader.Scan(rows.Where(static app => app.EstimatedSize == default && app.ConfirmedInstallLocation != null),
            token =>
            {
                var sizes = new FastSizeGenerator(token);
                return app =>
                {
                    var key = CacheKey.For(app);
                    var location = app.ConfirmedInstallLocation;
                    var size = location == null ? null : measure == null ? sizes.Measure(location) : measure(location, token);
                    if (key.HasValue && size.HasValue) estimates[key.Value] = size.Value.GetKbSize();
                    return new Result(app, location, key, size);
                };
            }, Apply, token =>
            {
                if (cache is not ApplicationUninstallerFactoryCache writable) return;
                try { writable.SaveMeasuredSizes(estimates, token); }
                catch (Exception error) when (ExternalFailure.Path(error)) { Trace.WriteLine(error); }
            });
    }

    private void Apply(IReadOnlyList<Result> batch, int remaining)
    {
        var changed = new List<ApplicationUninstallerEntry>(batch.Count);
        foreach (var (app, location, key, size) in batch)
        {
            if (size == null || app.EstimatedSize != default || CacheKey.For(app) != key ||
                !string.Equals(location, app.ConfirmedInstallLocation, StringComparison.OrdinalIgnoreCase)) continue;
            app.EstimatedSize = size.Value;
            changed.Add(app);
        }
        if (changed.Count != 0 || remaining == 0) report(changed, remaining);
    }

    internal void Stop() => _reader.Stop();
    public void Dispose() => _reader.Dispose();
}
