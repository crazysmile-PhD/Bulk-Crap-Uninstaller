#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList;

// One low-priority reader per kind of work, with at most one replacement pending.
// Only the latest request may update the view, even if a callback is already queued.
internal sealed class InventoryReader<T>(string name, Action<Action> post) : IDisposable
{
    private const int BatchSize = 32;
    private sealed record Request(ApplicationUninstallerEntry[] Rows,
        Func<CancellationToken, Func<ApplicationUninstallerEntry, T>> Open,
        Action<IReadOnlyList<T>, int> Report, Action<CancellationToken>? Finish);

    private readonly Lock _gate = new();
    private volatile Request? _current;
    private Action? _cancelActive;
    private bool _running;
    private bool _disposed;

    internal void Scan(IEnumerable<ApplicationUninstallerEntry> rows,
        Func<CancellationToken, Func<ApplicationUninstallerEntry, T>> open,
        Action<IReadOnlyList<T>, int> report, Action<CancellationToken>? finish = null)
    {
        var items = rows.Distinct<ApplicationUninstallerEntry>(ReferenceEqualityComparer.Instance).ToArray();
        var request = new Request(items, open, report, finish);
        lock (_gate)
        {
            if (_disposed) return;
            _current = request;
            _cancelActive?.Invoke();
            if (items.Length != 0)
            {
                if (_running) return;
                _running = true;
                new Thread(Read) { IsBackground = true, Name = name, Priority = ThreadPriority.BelowNormal }.Start();
                return;
            }
        }
        Publish(request, [], 0);
    }

    internal void Stop()
    {
        lock (_gate)
        {
            _current = null;
            _cancelActive?.Invoke();
        }
    }

    private void Read()
    {
        Request? previous = null;
        while (true)
        {
            Request request;
            using var stop = new CancellationTokenSource();
            lock (_gate)
            {
                if (_current is not { Rows.Length: > 0 } || ReferenceEquals(previous, _current))
                {
                    _running = false;
                    return;
                }
                previous = request = _current;
                // Only the worker owns and disposes the source. The UI can
                // cancel the active operation until the worker retires it.
                _cancelActive = stop.Cancel;
            }

            try { ReadRows(request, stop.Token); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Surface unexpected errors through the same UI handler as foreground work.
                post(ExceptionDispatchInfo.Capture(error).Throw);
            }
            finally { lock (_gate) _cancelActive = null; }
        }
    }

    private void ReadRows(Request request, CancellationToken token)
    {
        var read = request.Open(token);
        var changed = new List<T>(BatchSize);
        var last = Stopwatch.GetTimestamp();
        for (var i = 0; i < request.Rows.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            changed.Add(read(request.Rows[i]));
            var remaining = request.Rows.Length - i - 1;
            if (remaining > 0 && (changed.Count == BatchSize || Stopwatch.GetElapsedTime(last).TotalMilliseconds >= 150))
            {
                Publish(request, changed.ToArray(), remaining);
                changed.Clear();
                last = Stopwatch.GetTimestamp();
            }
        }
        token.ThrowIfCancellationRequested();
        request.Finish?.Invoke(token);
        Publish(request, changed.ToArray(), 0);
    }

    private void Publish(Request request, T[] changed, int remaining)
    {
        if (!ReferenceEquals(_current, request)) return;
        post(() =>
        {
            if (ReferenceEquals(_current, request)) request.Report(changed, remaining);
        });
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        Stop();
    }
}
