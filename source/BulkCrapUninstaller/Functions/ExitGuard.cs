#nullable enable
using System;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Functions;

internal sealed class ExitGuard(Func<bool> confirm, Action restart)
{
    private bool _confirming;
    private bool _approved;

    internal bool ResetSettingsRequested { get; private set; }

    internal void OnClosing(FormClosingEventArgs e)
    {
        if (e.Cancel || _approved || e.CloseReason is not (CloseReason.UserClosing or CloseReason.ApplicationExitCall)) return;
        e.Cancel = !Confirm();
    }

    private bool Confirm()
    {
        if (_confirming) return false;
        _confirming = true;
        try { return confirm(); }
        finally { _confirming = false; }
    }

    internal void Restart(bool resetSettings = false) => Run(restart, resetSettings);
    internal void SelfUninstall(Action startAndExit) => Run(startAndExit, false);

    private void Run(Action exit, bool resetSettings)
    {
        if (_approved || !Confirm()) return;
        // WinForms raises ApplicationExitCall synchronously during Exit/Restart.
        // Approval and a pending reset are valid only for this particular attempt.
        _approved = true;
        ResetSettingsRequested = resetSettings;
        try { exit(); }
        finally
        {
            ResetSettingsRequested = false;
            _approved = false;
        }
    }
}
