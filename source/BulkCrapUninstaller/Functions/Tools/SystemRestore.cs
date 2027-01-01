#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.IO;

namespace BulkCrapUninstaller.Functions.Tools;

internal sealed class SystemRestore(Func<string, long> start, Action<long> end,
    Func<Form?, string, Action<LoadingProgress>, Exception?> showDialog) : IDisposable
{
    private const long Starting = -1, Disposed = -2;
    private long _sequence;

    internal SystemRestore() : this(SysRestore.StartRestore, SysRestore.EndRestore, LoadingDialog.ShowDialog) { }

    internal bool Begin(int count, Form? owner = null)
    {
        if (Interlocked.CompareExchange(ref _sequence, Starting, 0) != 0)
            throw new InvalidOperationException("The restore scope has already been used.");
        var description = MessageBoxes.GetSystemRestoreDescription(count);
        var error = showDialog(owner, Localisable.LoadingDialogTitleCreatingRestorePoint, progress =>
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref _sequence) == Disposed) return;
            var sequence = start(description);
            // The owner can close during the OS call. Either Dispose takes the
            // published sequence or this worker closes the late point itself.
            if (Interlocked.CompareExchange(ref _sequence, sequence, Starting) == Disposed && sequence > 0)
                end(sequence);
        });
        if (error == null) return Volatile.Read(ref _sequence) > 0;
        if (error is OperationCanceledException) return false;
        if (count > 0) return MessageBoxes.SysRestoreContinueAfterError(error.Message) == MessageBoxes.PressedButton.Yes;
        PremadeDialogs.GenericError(error);
        return false;
    }

    public void Dispose()
    {
        var sequence = Interlocked.Exchange(ref _sequence, Disposed);
        if (sequence <= 0) return;
        try { end(sequence); }
        catch (Exception error) when (error is IOException or Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            PremadeDialogs.GenericError(error);
        }
    }
}
