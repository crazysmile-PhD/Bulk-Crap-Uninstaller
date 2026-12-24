/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Forms;

internal sealed partial class PropertiesWindow : Form
{
    private readonly string _titleBeginning;
    private readonly ComboBox _applications = new()
    {
        Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = UninstallTools.Properties.Localisation.DisplayName,
        AutoCompleteSource = AutoCompleteSource.ListItems,
        AutoCompleteMode = AutoCompleteMode.SuggestAppend
    };
    private int _revision;

    public PropertiesWindow()
    {
        InitializeComponent();
        Icon = Resources.Icon_Logo;
        _titleBeginning = Text;
        Controls.Add(_applications);
        _applications.SelectedIndexChanged += OnSelectedTabChanged;
        Shown += OnSelectedTabChanged;
        dataGridView1.RowTemplate.Height = LogicalToDeviceUnits(38);
        dataGridView1.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        dataGridView1.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        tabControl2.ItemSize = new Size(0, LogicalToDeviceUnits(40));
        tabControl2.Height = tabControl2.ItemSize.Height + LogicalToDeviceUnits(6);
        tabControl2.Padding = new Point(LogicalToDeviceUnits(14), 0);
    }

    internal void ShowPropertiesDialog(IWin32Window owner, IEnumerable<ApplicationUninstallerEntry> targets)
    {
        var choices = targets.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new Choice<ApplicationUninstallerEntry>(x, static app =>
                string.IsNullOrEmpty(app.InstallLocation) ? app.DisplayName : $"{app.DisplayName}   ({app.InstallLocation})"))
            .ToArray();
        if (choices.Length == 0) return;
        _applications.Visible = choices.Length > 1;
        _applications.Items.AddRange(choices);
        _applications.SelectedIndex = 0;
        StartPosition = FormStartPosition.CenterParent;
        ShowDialog(owner);
    }

    private void contextMenuStrip1_Opening(object? sender, CancelEventArgs e) =>
        e.Cancel = dataGridView1.SelectedCells.Count == 0;

    private void copyToClipboardToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        try
        {
            if (dataGridView1.GetClipboardContent() is { } content) Clipboard.SetDataObject(content, true);
        }
        catch (ExternalException ex) { PremadeDialogs.GenericError(ex); }
    }

    private void dataGridView1_KeyUp(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Apps || dataGridView1.CurrentCell is not { } cell) return;
        var bounds = dataGridView1.GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, true);
        contextMenuStrip1.Show(dataGridView1, bounds.Left, bounds.Bottom);
        e.Handled = true;
    }

    private void DetachTable()
    {
        var table = dataGridView1.DataSource as DataTable;
        dataGridView1.DataSource = null;
        table?.Dispose();
    }

    private async void OnSelectedTabChanged(object? sender, EventArgs e)
    {
        if (!Visible || _applications.SelectedItem is not Choice<ApplicationUninstallerEntry> app) return;
        var page = tabControl2.SelectedIndex switch
        {
            0 => InfoType.Overview,
            1 => InfoType.FileInfo,
            2 => InfoType.Registry,
            3 => InfoType.Certificate,
            _ => InfoType.Invalid
        };
        if (page == InfoType.Invalid) return;

        var revision = ++_revision;
        Text = _titleBeginning + app.Value.DisplayName;
        DetachTable();
        UseWaitCursor = true;
        try
        {
            // File versions, registry access and certificate verification may block. A previous
            // selection must not overwrite the current page if it takes longer to finish.
            var table = await Task.Run(() => AppPropertiesGatherer.GetInfo(app.Value, page)).ConfigureAwait(true);
            if (IsDisposed || Disposing || !Visible || revision != _revision)
            {
                table.Dispose();
                return;
            }
            dataGridView1.DataSource = table;
            if (dataGridView1.Columns.Count > 0)
            {
                dataGridView1.Columns[0].FillWeight = 35;
                dataGridView1.Sort(dataGridView1.Columns[0], ListSortDirection.Ascending);
            }
        }
        finally
        {
            if (revision == _revision && !IsDisposed && !Disposing) UseWaitCursor = false;
        }
    }

    private void PropertiesWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Escape) return;
        if (contextMenuStrip1.Visible) contextMenuStrip1.Hide();
        else if (_applications.DroppedDown) _applications.DroppedDown = false;
        else Close();
        e.SuppressKeyPress = true;
    }

    private void saveFileDialog1_FileOk(object? sender, CancelEventArgs e)
    {
        if (dataGridView1.GetClipboardContent() is not { } content) return;
        try
        {
            var text = content.GetText();
            LocalFile.Replace(saveFileDialog1.FileName, stream =>
            {
                using var writer = new StreamWriter(stream);
                writer.Write(text);
            });
        }
        catch (Exception ex) when (ExternalFailure.Path(ex))
        {
            e.Cancel = true;
            MessageBoxes.ExportFailed(ex.Message, this);
        }
    }

    private void saveToFileToolStripMenuItem_Click(object? sender, EventArgs e) => saveFileDialog1.ShowDialog(this);
}
