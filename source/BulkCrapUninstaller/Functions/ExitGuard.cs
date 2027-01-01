#nullable enable
using System;
using System.Windows.Forms;
using Klocman;

namespace BulkCrapUninstaller.Functions;

internal sealed class ExitGuard(Func<bool> confirm, Action restart, Action<Exception>? restartFailed = null)
{
    private bool _confirming;
    private bool _approved;
    private bool _resetApplied;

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

    internal void Restart(bool resetSettings = false)
    {
        Exception? failure = null;
        Run(() =>
        {
            try { restart(); }
            catch (Exception error) when (restartFailed != null && ExternalFailure.Deployment(error))
            {
                failure = error;
            }
        }, resetSettings);
        // An error dialog can process window messages. Disarm the reset first.
        if (failure != null) restartFailed!(failure);
    }

    internal void PersistSettings(Action save, Action reset)
    {
        if (!ResetSettingsRequested) save();
        else if (!_resetApplied)
        {
            _resetApplied = true;
            reset();
        }
    }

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
            _resetApplied = false;
            _approved = false;
        }
    }
}
