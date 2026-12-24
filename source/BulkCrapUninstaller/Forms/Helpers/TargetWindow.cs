/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using BulkCrapUninstaller.Properties;
using BulkCrapUninstaller.Functions;
using Klocman.Tools;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Forms;

internal sealed partial class TargetWindow : Form
{
    private ICollection<DirectoryInfo>? _selection;

    private TargetWindow(Action<bool> showMain)
    {
        InitializeComponent();
        fileTargeter1.DirectoriesSelected += (_, e) => SelectFolders(e.SelectedFiles);
        windowTargeter1.PickingStarted += (_, _) => showMain(false);
        windowTargeter1.PickingEnded += path =>
        {
            showMain(true);
            if (path != null && !PathTools.IsFilesystemPathInsideBasePath(Program.AssemblyLocation.FullName, path, true))
                SelectFolders(ApplicationTargets.Directories([path]));
        };
    }

    private void SelectFolders(ICollection<DirectoryInfo> folders)
    {
        if (folders.Count == 0)
        {
            MessageBox.Show(this, Localisable.TargetWindow_NoFilesSelected_Message,
                Localisable.TargetWindow_NoFilesSelected_Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _selection = folders;
        DialogResult = DialogResult.OK;
    }

    internal static ICollection<DirectoryInfo>? ShowDialog(IWin32Window owner, Action<bool> showMain)
    {
        using var window = new TargetWindow(showMain) { StartPosition = FormStartPosition.Manual };
        var cursor = Cursor.Position;
        var screen = Screen.FromPoint(cursor).WorkingArea;
        var center = window.windowTargeter1.Height / 2;
        window.Location = new Point(
            Math.Clamp(cursor.X - center - 10, screen.Left, Math.Max(screen.Left, screen.Right - window.Width)),
            Math.Clamp(cursor.Y - center - 30, screen.Top, Math.Max(screen.Top, screen.Bottom - window.Height)));
        try { return window.ShowDialog(owner) == DialogResult.OK ? window._selection : null; }
        finally { if (owner is Form { Visible: false, IsDisposed: false }) showMain(true); }
    }
}
