/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Klocman.Controls;

internal sealed partial class WindowTargeter : UserControl
{
    private readonly string _helpText;
    private bool _picking;
    private nint _hovered;
    private Rectangle _frame;
    private WindowIdentity? _preview;

    internal WindowTargeter()
    {
        InitializeComponent();
        _helpText = label2.Text;
        label1.UseMnemonic = label2.UseMnemonic = label3.UseMnemonic = false;
        pictureBox1.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _picking) return;
            _picking = true;
            pictureBox1.Cursor = Cursors.Cross;
            PickingStarted?.Invoke(this, EventArgs.Empty);
        };
        pictureBox1.MouseMove += (_, _) => Preview();
        pictureBox1.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) Finish(true); };
        pictureBox1.MouseCaptureChanged += (_, _) => { if (!pictureBox1.Capture) Finish(false); };
    }

    internal event EventHandler? PickingStarted;
    internal event Action<string?>? PickingEnded;

    private void Preview()
    {
        if (!_picking) return;
        var handle = WindowUnderCursor();
        if (handle == _hovered) return;
        ClearPreview();
        _hovered = handle;
        if (WindowIdentity.Read(handle) is not { } target || !GetWindowRect(handle, out var rect)) return;
        _preview = target;
        _frame = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        ControlPaint.DrawReversibleFrame(_frame, Color.Black, FrameStyle.Thick);
        label1.Text = Path.GetFileName(target.FileName);
        label2.Text = Title(handle);
        label3.Text = target.FileName;
    }

    private void Finish(bool selected)
    {
        if (!_picking) return;
        _picking = false;
        var file = selected && _preview is { } preview && preview == WindowIdentity.Read(WindowUnderCursor())
            ? preview.FileName : null;
        ClearPreview();
        pictureBox1.Cursor = Cursors.Default;
        PickingEnded?.Invoke(file);
    }

    private void ClearPreview()
    {
        if (!_frame.IsEmpty) ControlPaint.DrawReversibleFrame(_frame, Color.Black, FrameStyle.Thick);
        _frame = Rectangle.Empty;
        _preview = null;
        _hovered = 0;
        label1.Text = label3.Text = string.Empty;
        label2.Text = _helpText;
    }

    private static nint WindowUnderCursor() => GetAncestor(WindowFromPoint(Cursor.Position), 2); // GA_ROOT

    // GetWindowText reads the caption maintained by Windows for another process.
    // Never send a synchronous WM_GETTEXT to an unresponsive application.
    private static string Title(nint handle)
    {
        var buffer = new char[512];
        return new string(buffer, 0, GetWindowTextW(handle, buffer, buffer.Length));
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Rect
    {
        public readonly int Left;
        public readonly int Top;
        public readonly int Right;
        public readonly int Bottom;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint WindowFromPoint(Point point);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetAncestor(nint handle, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(nint handle, [Out] char[] text, int length);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint handle, out Rect rect);
}

// Both window handles and PIDs can be reused. Recheck the process lifetime and
// the image at release instead of silently selecting a different installation.
internal readonly record struct WindowIdentity(nint Handle, int ProcessId, DateTime Started, string FileName)
{
    internal static WindowIdentity? Read(nint handle)
    {
        if (handle == 0 || GetWindowThreadProcessId(handle, out var id) == 0 || id == Environment.ProcessId || id <= 0)
            return null;
        try
        {
            using var process = Process.GetProcessById(id);
            using var module = process.MainModule;
            if (module == null || !Path.IsPathFullyQualified(module.FileName)) return null;
            var target = new WindowIdentity(handle, id, process.StartTime, module.FileName);
            return !process.HasExited && GetWindowThreadProcessId(handle, out var current) != 0 && current == id ? target : null;
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex)) { return null; }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint handle, out int processId);
}
