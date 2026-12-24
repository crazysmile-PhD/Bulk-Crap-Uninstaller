#nullable enable
using System;
using System.Threading;

namespace BulkCrapUninstaller.Functions;

// Modal WinForms loops can dispatch another command on the same UI thread.
// A monitor alone allows that nested command. Reserve the operation before
// waiting for the current certificate read, then exclude reads until it ends.
internal sealed class UninstallGate
{
    private int _busy;
    internal object FileAccess { get; } = new();

    internal IDisposable? TryEnter()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return null;
        try
        {
            var lease = new Lease(this);
            Monitor.Enter(FileAccess);
            return lease;
        }
        catch
        {
            Volatile.Write(ref _busy, 0);
            throw;
        }
    }

    private sealed class Lease(UninstallGate gate) : IDisposable
    {
        private UninstallGate? _gate = gate;

        public void Dispose()
        {
            if (_gate is not { } owner) return;
            Monitor.Exit(owner.FileAccess);
            _gate = null;
            Volatile.Write(ref owner._busy, 0);
        }
    }
}
