#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList;

// One reader per window. Only the most recent view should consume I/O or receive updates.
// Replacing the view and retiring the reader use the same lock, so work cannot be stranded.
internal sealed class CertificateScanner(
    object fileGate,
    Action<Action> post,
    Action<IReadOnlyList<ApplicationUninstallerEntry>, int> report,
    Action<ApplicationUninstallerEntry>? inspect = null) : IDisposable
{
    private const int BatchSize = 32;
    private readonly Lock _gate = new();
    private volatile ApplicationUninstallerEntry[]? _current;
    private bool _running;
    private bool _disposed;

    internal void Scan(IEnumerable<ApplicationUninstallerEntry> rows)
    {
        var items = rows.Where(static item => !item.CertificateChecked)
            .Distinct<ApplicationUninstallerEntry>(ReferenceEqualityComparer.Instance).ToArray();
        lock (_gate)
        {
            if (_disposed) return;
            _current = items;
            if (items.Length > 0)
            {
                if (_running) return;
                _running = true;
                new Thread(Read) { IsBackground = true, Name = "BCU certificate scan", Priority = ThreadPriority.BelowNormal }.Start();
                return;
            }
        }
        Publish(items, [], 0);
    }

    internal void Stop()
    {
        lock (_gate) _current = null;
    }

    private void Read()
    {
        ApplicationUninstallerEntry[]? previous = null;
        while (true)
        {
            ApplicationUninstallerEntry[] items;
            lock (_gate)
            {
                if (_current is not { Length: > 0 } || ReferenceEquals(previous, _current))
                {
                    _running = false;
                    return;
                }
                items = _current;
            }

            previous = items;
            var changed = new List<ApplicationUninstallerEntry>(BatchSize);
            var last = Stopwatch.GetTimestamp();
            for (var i = 0; i < items.Length && ReferenceEquals(_current, items); i++)
            {
                var item = items[i];
                lock (fileGate)
                {
                    if (!ReferenceEquals(_current, items)) break;
                    if (!item.CertificateChecked)
                    {
                        if (inspect == null) item.GetCertificate();
                        else inspect(item);
                    }
                }
                changed.Add(item);
                if (i + 1 < items.Length && (changed.Count == BatchSize || Stopwatch.GetElapsedTime(last).TotalMilliseconds >= 150))
                {
                    Publish(items, changed.ToArray(), items.Length - i - 1);
                    changed.Clear();
                    last = Stopwatch.GetTimestamp();
                }
            }
            Publish(items, changed.ToArray(), 0);
        }
    }

    private void Publish(ApplicationUninstallerEntry[] items, ApplicationUninstallerEntry[] changed, int remaining)
    {
        if (!ReferenceEquals(_current, items)) return;
        post(() =>
        {
            if (ReferenceEquals(_current, items)) report(changed, remaining);
        });
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _current = null;
        }
    }
}
