#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using ModelList;
using UninstallTools;

namespace BulkCrapUninstaller.Forms;

internal sealed partial class MainWindow
{
    private void ConfigureShortcuts()
    {
        reloadUninstallersToolStripMenuItem.ShortcutKeys = Keys.F5;
        loadUninstallerListToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.O;
        settingsToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.P;
        searchToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.F;
        var converter = new KeysConverter();
        exitToolStripMenuItem.ShortcutKeyDisplayString = converter.ConvertToString(Keys.Alt | Keys.F4);
        _listShortcuts = new()
        {
            [Keys.Delete] = uninstallToolStripMenuItem,
            [Keys.Shift | Keys.Delete] = quietUninstallToolStripMenuItem,
            [Keys.Control | Keys.Shift | Keys.Delete] = manualUninstallToolStripMenuItem,
            [Keys.Control | Keys.C] = copyFullInformationToolStripMenuItem,
            [Keys.Alt | Keys.Enter] = propertiesToolStripMenuItem,
            [Keys.Control | Keys.B] = createBackupToolStripMenuItem,
            [Keys.Control | Keys.R] = openKeyInRegeditToolStripMenuItem
        };
        foreach (var (keys, command) in _listShortcuts)
            command.ShortcutKeyDisplayString = converter.ConvertToString(keys);
    }

    private Dictionary<Keys, ToolStripMenuItem>? _listShortcuts;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Enabled && keyData == Keys.F3)
        {
            searchToolStripMenuItem.PerformClick();
            return true;
        }
        if (Enabled && _listShortcuts != null && uninstallerObjectListView.ContainsFocus &&
            _listShortcuts.TryGetValue(keyData, out var command))
        {
            if (command.Enabled && !_listView.CheckIsAppDisposed()) command.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static void ApplySystemStyles(Control parent, bool system)
    {
        var style = system ? FlatStyle.System : FlatStyle.Standard;
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case BulkCrapUninstaller.Controls.ListLegend: continue;
                case ButtonBase button: button.FlatStyle = style; break;
                case Label label: label.FlatStyle = style; break;
                case GroupBox group: group.FlatStyle = style; break;
                case ComboBox combo: combo.FlatStyle = style; break;
                case ToolStrip strip:
                    strip.RenderMode = system ? ToolStripRenderMode.System : ToolStripRenderMode.ManagerRenderMode;
                    break;
            }
            if (control.HasChildren) ApplySystemStyles(control, system);
        }
    }

    private readonly CheckBox _filtersButton = new() { Appearance = Appearance.Button, AutoCheck = false };
    private readonly ToolStripLabel _selectionSummary = new();
    private static readonly ComponentResourceManager Captions = new(typeof(MainWindow));

    private static string Caption(string key) =>
        Captions.GetString("Inventory" + key, CultureInfo.CurrentUICulture) ?? key;

    private void ConfigureInventoryCommands()
    {
        var list = uninstallerObjectListView;
        ModelColumn<ApplicationUninstallerEntry>[] defaults =
        [
            olvColumnDisplayName, olvColumnPublisher, olvColumnSize, olvColumnDisplayVersion,
            olvColumnInstallDate, olvColumnCertificate, olvColumnRating
        ];
        foreach (var column in list.AllColumns)
        {
            column.IsVisible = defaults.Contains(column);
            column.LastPosition = Array.IndexOf(defaults, column);
        }

        olvColumnRating.IsAvailable = Settings.Default.MiscUserRatings;
        olvColumnCertificate.IsAvailable = Settings.Default.AdvancedTestCertificates;

        olvColumnDisplayName.Width = LogicalToDeviceUnits(300);
        olvColumnDisplayName.FillsFreeSpace = true;
        olvColumnDisplayName.MinimumWidth = LogicalToDeviceUnits(152);
        olvColumnPublisher.Width = LogicalToDeviceUnits(230);
        olvColumnDisplayVersion.Width = LogicalToDeviceUnits(130);
        olvColumnInstallDate.Width = LogicalToDeviceUnits(148);
        olvColumnSize.Width = LogicalToDeviceUnits(112);
        olvColumnCertificate.Width = LogicalToDeviceUnits(140);
        list.RebuildColumns();
        list.HideSelection = false;
        list.CheckOnRowClick = true;
        settingsSidebarPanel.AutoScroll = true;

        var field = filterEditor1.TakeSearchField();
        field.PlaceholderText = Caption("Search") + "    Ctrl+F";
        field.AccessibleName = Caption("Search");
        _filtersButton.Text = Caption("Filters");
        _filtersButton.TextAlign = ContentAlignment.MiddleCenter;
        _filtersButton.Click += (_, _) => _setMan.Selected.Settings.ToolbarsShowSettings = !_filtersButton.Checked;
        var search = new InventorySearch(field, _filtersButton, Caption("Title"), Caption("Clear"))
        {
            Dock = DockStyle.Top,
            TabIndex = 0
        };
        Controls.Add(search);
        Controls.SetChildIndex(search, Controls.IndexOf(menuStrip));

        foreach (ToolStripItem item in menuStrip.Items) item.Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(6), LogicalToDeviceUnits(8), LogicalToDeviceUnits(6));
        var more = new ToolStripDropDownButton(Caption("More"));
        var columns = new ToolStripMenuItem(Caption("Columns"));
        columns.Click += (_, _) => list.ShowColumns();
        var measure = new ToolStripMenuItem(Caption("Measure"));
        more.DropDownOpening += (_, _) => measure.Enabled = _listView.SelectedUninstallers.Any(
            row => row.EstimatedSize == default && row.ConfirmedInstallLocation != null);
        measure.Click += (_, _) => _sizes.Scan(_listView.SelectedUninstallers, Program.AppInfoCache.Capture());
        toolStrip.Items.Clear();
        more.DropDownItems.AddRange(new ToolStripItem[]
        {
            columns, measure, toolStripButtonSelInv, toolStripSeparator21, toolStripButton2,
            toolStripButtonModify, toolStripButtonTarget, toolStripSeparator24, toolStripButton7, toolStripButton8
        });
        foreach (ToolStripItem item in more.DropDownItems)
        {
            item.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            item.Padding = new Padding(LogicalToDeviceUnits(6));
        }
        toolStripButton1.Text = Caption("Refresh");
        toolStrip.Items.AddRange(new ToolStripItem[]
        {
            toolStripButton1, toolStripSeparator22, toolStripButtonSelAll, toolStripButtonSelNone,
            _selectionSummary, toolStripButtonUninstall, toolStripButtonProperties, more
        });
        toolStrip.Font = list.Font;
        toolStrip.BackColor = SystemColors.Window;
        toolStrip.Padding = new Padding(LogicalToDeviceUnits(6), LogicalToDeviceUnits(5),
            LogicalToDeviceUnits(10), LogicalToDeviceUnits(5));
        toolStrip.ImageScalingSize = new Size(LogicalToDeviceUnits(18), LogicalToDeviceUnits(18));
        foreach (ToolStripItem command in toolStrip.Items)
        {
            if (command is ToolStripSeparator) continue;
            command.DisplayStyle = command == toolStripButton1 ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            command.Padding = new Padding(LogicalToDeviceUnits(10), LogicalToDeviceUnits(9),
                LogicalToDeviceUnits(10), LogicalToDeviceUnits(9));
            command.Margin = new Padding(LogicalToDeviceUnits(2));
        }
        toolStripButtonUninstall.Alignment = ToolStripItemAlignment.Right;
        toolStripButtonUninstall.Overflow = ToolStripItemOverflow.Never;
        toolStripButtonProperties.Alignment = ToolStripItemAlignment.Right;
        more.Alignment = ToolStripItemAlignment.Right;
        _selectionSummary.Overflow = ToolStripItemOverflow.AsNeeded;
        statusStrip1.Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(6),
            LogicalToDeviceUnits(18), LogicalToDeviceUnits(6));
        toolStripLabelTotal.AutoSize = true;
        toolStripLabelSize.AutoSize = true;
        RefreshSelectionSummary();
    }

    private void RefreshSelectionSummary()
    {
        var count = _listView?.SelectedUninstallerCount ?? 0;
        _selectionSummary.Text = count == 0 ? _appUninstaller?.LastDeepCleanup ?? string.Empty :
            UiText.Format(Localisable.MainWindow_Statusbar_StatusSelection, count)
            + "   ·   " + _listView?.GetSelectedSize();
        _selectionSummary.Visible = !string.IsNullOrEmpty(_selectionSummary.Text);
        if (SystemInformation.HighContrast) return;
        toolStripButtonUninstall.BackColor = count > 0 ? Color.FromArgb(9, 83, 157) : Color.FromArgb(233, 238, 244);
        toolStripButtonUninstall.ForeColor = count > 0 ? Color.White : SystemColors.GrayText;
    }
}
