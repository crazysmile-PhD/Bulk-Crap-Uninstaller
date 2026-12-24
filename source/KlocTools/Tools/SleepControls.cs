using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Klocman.Tools;

internal sealed class SleepControls
{
    private const uint Continuous = 0x80000000;
    private const uint SystemRequired = 0x00000001;

    private IntPtr _blockedWindow;
    private bool _holdingSleep;

    // Both requests are scoped to the UI thread. Only release requests Windows accepted.
    internal void Prevent(IntPtr windowHandle, string reason)
    {
        if (_blockedWindow != IntPtr.Zero && _blockedWindow != windowHandle) Release();
        if (!_holdingSleep)
        {
            _holdingSleep = SetThreadExecutionState(Continuous | SystemRequired) != 0;
            if (!_holdingSleep) Trace.WriteLine("Windows declined the execution-state request.");
        }
        if (_blockedWindow != IntPtr.Zero) return;
        if (ShutdownBlockReasonCreate(windowHandle, reason)) _blockedWindow = windowHandle;
        else Trace.WriteLine("Could not register a reason for delaying shutdown.");
    }

    internal void Release()
    {
        if (_blockedWindow != IntPtr.Zero)
        {
            if (!ShutdownBlockReasonDestroy(_blockedWindow)) Trace.WriteLine("Could not remove the shutdown reason.");
            _blockedWindow = IntPtr.Zero;
        }
        if (_holdingSleep)
        {
            _holdingSleep = SetThreadExecutionState(Continuous) == 0;
            if (_holdingSleep) Trace.WriteLine("Could not release the execution-state request.");
        }
    }

    // Honor the explicit sleep request. Do not force suspend or disable wake events.
    internal static bool PutToSleep() => Application.SetSuspendState(PowerState.Suspend, false, false);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShutdownBlockReasonCreate(IntPtr window, string reason);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShutdownBlockReasonDestroy(IntPtr window);
}
