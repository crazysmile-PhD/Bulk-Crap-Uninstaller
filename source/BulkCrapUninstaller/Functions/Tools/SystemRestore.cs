#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.IO;

namespace BulkCrapUninstaller.Functions.Tools;

internal sealed class SystemRestore : IDisposable
{
    private long _sequence;

    internal bool Begin(int count, Form? owner = null)
    {
        var description = MessageBoxes.GetSystemRestoreDescription(count);
        var error = LoadingDialog.ShowDialog(owner, Localisable.LoadingDialogTitleCreatingRestorePoint,
            _ => _sequence = SysRestore.StartRestore(description), waitForWorkOnCancel: true);
        if (error == null) return _sequence > 0;
        if (error is OperationCanceledException) return false;
        if (count > 0) return MessageBoxes.SysRestoreContinueAfterError(error.Message) == MessageBoxes.PressedButton.Yes;
        PremadeDialogs.GenericError(error);
        return false;
    }

    public void Dispose()
    {
        var sequence = _sequence;
        _sequence = 0;
        if (sequence <= 0) return;
        try { SysRestore.EndRestore(sequence); }
        catch (Exception error) when (error is IOException or Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            PremadeDialogs.GenericError(error);
        }
    }
}
