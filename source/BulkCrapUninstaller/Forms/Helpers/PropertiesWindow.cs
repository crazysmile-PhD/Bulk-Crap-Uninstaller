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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms.Tools;
using Klocman.Resources;
using UninstallTools;

namespace BulkCrapUninstaller.Forms;

internal sealed class PropertiesWindow : Form
{
    private static readonly ComponentResourceManager Captions = new(typeof(PropertiesWindow));
    private readonly Font _bodyFont = new(SystemFonts.MessageBoxFont!.FontFamily, 10.5f);
    private readonly ComboBox _applications = new()
    {
        Name = "applications", Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = UninstallTools.Properties.Localisation.DisplayName,
        AutoCompleteSource = AutoCompleteSource.ListItems, AutoCompleteMode = AutoCompleteMode.SuggestAppend,
        DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36, MaxDropDownItems = 8
    };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AccessibleName = Caption("$this"), ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
        ColumnHeadersHeight = 38, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells, BackgroundColor = SystemColors.Window,
        BorderStyle = BorderStyle.FixedSingle, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        SelectionMode = DataGridViewSelectionMode.CellSelect, GridColor = SystemColors.ControlLight
    };
    private readonly ContextMenuStrip _menu = new();
    private readonly Button _copy = ActionButton(Caption("copyToClipboardToolStripMenuItem"));
    private readonly Button _save = ActionButton(Caption("saveToFileToolStripMenuItem"));
    private readonly RadioButton[] _sections =
    [
        Section(InfoType.Overview, "tabPageOverview"),
        Section(InfoType.FileInfo, "tabPageFileInfo"),
        Section(InfoType.Registry, "tabPageRegistry"),
        Section(InfoType.Certificate, "tabPageCertificate")
    ];
    private InfoType _page = InfoType.Overview;
    private int _revision;

    private static string Caption(string key) =>
        (Captions.GetString(key + ".Text", CultureInfo.CurrentUICulture) ?? key).Trim();

    private static RadioButton Section(InfoType type, string key) => new()
    {
        Text = Caption(key), Tag = type, Name = key, Appearance = Appearance.Button,
        Dock = DockStyle.Fill, MinimumSize = new Size(0, 44), TextAlign = ContentAlignment.MiddleCenter,
        AutoSize = true, UseVisualStyleBackColor = true, Margin = new Padding(2, 8, 2, 8)
    };

    private static Button ActionButton(string text) => new()
    {
        Text = text, MinimumSize = new Size(100, 42), AutoSize = true, Padding = new Padding(9, 2, 9, 2),
        UseVisualStyleBackColor = true
    };

    internal PropertiesWindow()
    {
        SuspendLayout();
        Text = Caption("$this");
        Icon = Resources.Icon_Logo;
        Font = _bodyFont;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(850, 610);
        MinimumSize = new Size(580, 420);
        Padding = new Padding(14);
        _applications.DrawItem += DrawApplication;
        _applications.SelectedIndexChanged += RefreshDetails;
        _applications.DropDownClosed += (_, _) => Invalidate(true);
        var sections = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = _sections.Length, RowCount = 1,
            TabIndex = 1
        };
        _sections[0].Checked = true;
        foreach (var section in _sections)
        {
            sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / _sections.Length));
            section.CheckedChanged += (_, e) =>
            {
                if (!section.Checked || section.Tag is not InfoType page) return;
                _page = page;
                RefreshDetails(section, e);
            };
            sections.Controls.Add(section);
        }
        _grid.TabIndex = 2;
        _grid.RowTemplate.MinimumHeight = 38;
        _grid.DefaultCellStyle.Padding = new Padding(9, 4, 9, 4);
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(9, 0, 0, 0);
        _grid.ContextMenuStrip = _menu;
        _menu.Items.Add(_copy.Text, Resources.pagecopy, CopySelection);
        _menu.Items.Add(_save.Text, Resources.save, SaveSelection);
        _menu.Opening += (_, e) => e.Cancel = _grid.SelectedCells.Count == 0;
        var selectAll = ActionButton(CommonStrings.SelectAll);
        selectAll.Click += (_, _) => _grid.SelectAll();
        _copy.Click += CopySelection;
        _save.Click += SaveSelection;
        _grid.SelectionChanged += (_, _) => _copy.Enabled = _save.Enabled = _grid.SelectedCells.Count > 0;
        var close = ActionButton(Buttons.ButtonClose);
        close.DialogResult = DialogResult.Cancel;
        close.Click += (_, _) => Close();
        CancelButton = close;
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 3, Padding = new Padding(0, 8, 0, 0),
            FlowDirection = FlowDirection.RightToLeft
        };
        actions.Controls.Add(close);
        actions.Controls.Add(_save);
        actions.Controls.Add(_copy);
        actions.Controls.Add(selectAll);
        Controls.Add(_grid);
        Controls.Add(actions);
        Controls.Add(sections);
        Controls.Add(_applications);
        _applications.TabIndex = 0;
        Shown += RefreshDetails;
        ResumeLayout();
    }

    private void DrawApplication(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index >= 0)
        {
            var bounds = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(8), 0);
            TextRenderer.DrawText(e.Graphics, _applications.GetItemText(_applications.Items[e.Index]), e.Font, bounds, e.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        e.DrawFocusRectangle();
    }

    internal bool SetApplications(IEnumerable<ApplicationUninstallerEntry> targets)
    {
        var choices = targets.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new Choice<ApplicationUninstallerEntry>(x, static app =>
                string.IsNullOrEmpty(app.InstallLocation) ? app.DisplayName : $"{app.DisplayName}   ({app.InstallLocation})"))
            .ToArray();
        if (choices.Length == 0) return false;
        _applications.Visible = choices.Length > 1;
        _applications.Items.AddRange(choices);
        _applications.SelectedIndex = 0;
        return true;
    }

    internal void ShowPropertiesDialog(IWin32Window owner, IEnumerable<ApplicationUninstallerEntry> targets)
    {
        if (SetApplications(targets)) ShowDialog(owner);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))
        {
            var current = Array.FindIndex(_sections, section => section.Checked);
            var offset = keyData.HasFlag(Keys.Shift) ? -1 : 1;
            var next = _sections[(current + offset + _sections.Length) % _sections.Length];
            next.Checked = true;
            next.Focus();
            return true;
        }
        if (keyData == (Keys.Control | Keys.S))
        {
            if (_save.Enabled) SaveSelection(this, EventArgs.Empty);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void DetachTable()
    {
        var table = _grid.DataSource as DataTable;
        _grid.DataSource = null;
        table?.Dispose();
    }

    private async void RefreshDetails(object? sender, EventArgs e)
    {
        if (!Visible || _applications.SelectedItem is not Choice<ApplicationUninstallerEntry> app) return;
        var page = _page;
        var revision = ++_revision;
        Text = $"{Caption("$this")} – {app.Value.DisplayName}";
        DetachTable();
        _copy.Enabled = _save.Enabled = false;
        UseWaitCursor = true;
        try
        {
            // Only the requested page may replace the table, even if a certificate takes longer to verify.
            var table = await Task.Run(() => AppPropertiesGatherer.GetInfo(app.Value, page)).ConfigureAwait(true);
            if (IsDisposed || Disposing || !Visible || revision != _revision)
            {
                table.Dispose();
                return;
            }
            _grid.DataSource = table;
            if (_grid.Columns.Count == 2)
            {
                _grid.Columns[0].FillWeight = 38;
                _grid.Columns[1].FillWeight = 62;
                _grid.Columns[0].DefaultCellStyle.BackColor = SystemColors.ControlLightLight;
                if (_grid.Rows.Count > 0) _grid.CurrentCell = _grid.Rows[0].Cells[1];
            }
        }
        finally
        {
            if (revision == _revision && !IsDisposed && !Disposing) UseWaitCursor = false;
        }
    }

    private void CopySelection(object? sender, EventArgs e)
    {
        try
        {
            if (_grid.GetClipboardContent() is { } content) Clipboard.SetDataObject(content, true);
        }
        catch (ExternalException ex) { PremadeDialogs.GenericError(ex); }
    }

    private void SaveSelection(object? sender, EventArgs e)
    {
        if (_grid.GetClipboardContent() is not { } content) return;
        using var dialog = new SaveFileDialog
        {
            DefaultExt = "txt", Title = Captions.GetString("saveFileDialog1.Title", CultureInfo.CurrentUICulture),
            Filter = Captions.GetString("saveFileDialog1.Filter", CultureInfo.CurrentUICulture)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var text = content.GetText();
            LocalFile.Replace(dialog.FileName, stream =>
            {
                using var writer = new StreamWriter(stream);
                writer.Write(text);
            });
        }
        catch (Exception ex) when (ExternalFailure.Path(ex))
        {
            MessageBoxes.ExportFailed(ex.Message, this);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            ++_revision;
            DetachTable();
            _menu.Dispose();
            _bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
