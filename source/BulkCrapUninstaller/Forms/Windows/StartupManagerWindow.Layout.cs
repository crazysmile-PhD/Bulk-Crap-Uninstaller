#nullable enable
using System;
using System.Drawing;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using ModelList;
using UninstallTools.Startup;
using UninstallTools.Startup.Service;

namespace BulkCrapUninstaller.Forms;

internal sealed partial class StartupManagerWindow
{
    private readonly ModelListView<StartupEntryBase> listView1 = new()
    {
        Dock = DockStyle.Fill, ShowGroups = false, HideSelection = false,
        ShowItemToolTips = true, AccessibleName = GetText("groupBox1.Text")
    };
    private readonly ComboBox comboBoxFilter = new()
    {
        Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, ItemHeight = 34,
        DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = GetText("$this.Text")
    };
    private readonly Button buttonRefresh = DialogLayout.ActionButton(GetText("buttonRefresh.Text"));
    private readonly Button buttonExport = DialogLayout.ActionButton(GetText("buttonExport.Text"));
    private readonly Button _open = DialogLayout.ActionButton(GetText("openFileLocationToolStripMenuItem.Text"));
    private readonly Button _enable = DialogLayout.ActionButton(GetText("enable.Text"));
    private readonly Button _disable = DialogLayout.ActionButton(GetText("disable.Text"));
    private readonly Font _bodyFont = new(SystemFonts.MessageBoxFont!.FontFamily, 10.5f);
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _serviceModes = new(GetText("ServiceMode"));
    private readonly ToolStripMenuItem _enableMenu = new(GetText("enable.Text"));
    private readonly ToolStripMenuItem _disableMenu = new(GetText("disable.Text"));
    private readonly ToolStripMenuItem runForAllUsersToolStripMenuItem = new(GetText("runForAllUsersToolStripMenuItem.Text"));
    private readonly ToolStripMenuItem moveToRegistryToolStripMenuItem = new(GetText("moveToRegistryToolStripMenuItem.Text"), Resources.arrow_right);
    private readonly ToolStripMenuItem deleteToolStripMenuItem = new(GetText("deleteToolStripMenuItem.Text"), Resources.delete);
    private readonly SaveFileDialog exportDialog = new()
    {
        DefaultExt = "txt", Filter = GetText("exportDialog.Filter"), Title = GetText("exportDialog.Title")
    };
    private readonly FolderBrowserDialog folderBrowserDialog = new() { Description = GetText("folderBrowserDialog.Description") };

    private void InitializeComponent()
    {
        SuspendLayout();
        Text = GetText("$this.Text");
        Font = _bodyFont;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(980, 626);
        MinimumSize = new Size(650, 380);
        Padding = new Padding(12);

        var top = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 4, RowCount = 1,
            AutoSize = true, Padding = new Padding(0, 0, 0, 8), TabIndex = 0 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        comboBoxFilter.Items.AddRange([GetText("comboBoxFilter.Items"), GetText("comboBoxFilter.Items1"),
            GetText("comboBoxFilter.Items2"), GetText("comboBoxFilter.Items3")]);
        comboBoxFilter.DrawItem += (_, args) =>
        {
            args.DrawBackground();
            if (args.Index >= 0)
                TextRenderer.DrawText(args.Graphics, comboBoxFilter.Items[args.Index]?.ToString(), args.Font,
                    Rectangle.Inflate(args.Bounds, -6, 0), args.ForeColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            args.DrawFocusRectangle();
        };
        comboBoxFilter.SelectedIndexChanged += comboBoxFilter_SelectedIndexChanged;
        _enable.Click += EnableSelection;
        _disable.Click += DisableSelection;
        _open.Click += openFileLocationToolStripMenuItem_Click;
        top.Controls.Add(comboBoxFilter, 0, 0);
        top.Controls.Add(_enable, 1, 0);
        top.Controls.Add(_disable, 2, 0);
        top.Controls.Add(_open, 3, 0);

        var close = DialogLayout.ActionButton(GetText("buttonCancel.Text"));
        close.DialogResult = DialogResult.Cancel;
        close.Click += (_, _) => Close();
        CancelButton = close;
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true,
            Padding = new Padding(0, 8, 0, 0), TabIndex = 2
        };
        bottom.Controls.Add(close);
        bottom.Controls.Add(buttonExport);
        bottom.Controls.Add(buttonRefresh);
        buttonRefresh.Click += ReloadItems;
        buttonExport.Click += buttonExport_Click;
        exportDialog.FileOk += saveFileDialog1_FileOk;

        listView1.TabIndex = 1;
        listView1.ContextMenuStrip = _menu;
        listView1.SelectionChanged += SelectionChanged;
        listView1.ItemActivate += openFileLocationToolStripMenuItem_Click;
        _menu.Opening += contextMenuStrip1_Opening;
        _menu.Items.Add(GetText("openFileLocationToolStripMenuItem.Text"), Resources.folderopen, openFileLocationToolStripMenuItem_Click);
        _menu.Items.Add(GetText("openLinkLocationToolStripMenuItem.Text"), Resources.link, openLinkLocationToolStripMenuItem_Click);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(GetText("copyToClipboardToolStripMenuItem.Text"), Resources.pagecopy, copyToClipboardToolStripMenuItem_Click);
        _menu.Items.Add(GetText("createBackupToolStripMenuItem.Text"), Resources.page_duplicate, createBackupToolStripMenuItem_Click);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(moveToRegistryToolStripMenuItem);
        _menu.Items.Add(runForAllUsersToolStripMenuItem);
        foreach (var mode in new[] { StartMode.Automatic, StartMode.Manual, StartMode.Disabled })
        {
            var choice = new ToolStripMenuItem(ModeText(mode)) { Tag = mode };
            choice.Click += (_, _) => ChangeSelection(entry =>
            {
                if (entry is ServiceEntry service) service.SetMode(mode);
            });
            _serviceModes.DropDownItems.Add(choice);
        }
        _menu.Items.Add(_serviceModes);
        _menu.Items.Add(_enableMenu);
        _menu.Items.Add(_disableMenu);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(deleteToolStripMenuItem);
        _enableMenu.Click += EnableSelection;
        _disableMenu.Click += DisableSelection;
        runForAllUsersToolStripMenuItem.Click += runForAllUsersToolStripMenuItem_Click;
        moveToRegistryToolStripMenuItem.Click += moveToRegistryToolStripMenuItem_Click;
        deleteToolStripMenuItem.Click += deleteToolStripMenuItem_Click;

        Controls.Add(listView1);
        Controls.Add(top);
        Controls.Add(bottom);
        Shown += ReloadItems;
        ResumeLayout(true);
    }

    private ModelColumn<StartupEntryBase> Column(string key, int width, Func<StartupEntryBase, object?> value)
    {
        var column = new ModelColumn<StartupEntryBase> { Text = GetText(key), Width = width, Value = value, Name = key };
        listView1.AllColumns.Add(column);
        listView1.Columns.Add(column);
        return column;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
            _data?.Dispose();
            _data = null;
            listView1.Dispose();
            comboBoxFilter.Dispose();
            _enable.Dispose();
            _disable.Dispose();
            _open.Dispose();
            buttonRefresh.Dispose();
            buttonExport.Dispose();
            _serviceModes.Dispose();
            _enableMenu.Dispose();
            _disableMenu.Dispose();
            deleteToolStripMenuItem.Dispose();
            moveToRegistryToolStripMenuItem.Dispose();
            runForAllUsersToolStripMenuItem.Dispose();
            _menu.Dispose();
            _bodyFont.Dispose();
            exportDialog.Dispose();
            folderBrowserDialog.Dispose();
        }
        base.Dispose(disposing);
    }
}
