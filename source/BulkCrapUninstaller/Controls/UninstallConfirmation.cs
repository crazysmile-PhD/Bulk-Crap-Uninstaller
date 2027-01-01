#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using ModelList;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Forms;

internal sealed class UninstallConfirmation : UserControl
{
    private static readonly ComponentResourceManager Captions = new(typeof(UninstallConfirmation));
    private readonly ModelListView<Choice> _list = new()
    {
        Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable,
        ShowGroups = false, HideSelection = false, CanReorderRows = true
    };

    internal sealed class Choice(BulkUninstallEntry entry)
    {
        internal BulkUninstallEntry Entry { get; } = entry;
        internal bool Enabled { get; set; } = entry.CurrentStatus == UninstallStatus.Waiting;
        internal bool CanUninstall => Entry.CurrentStatus == UninstallStatus.Waiting;
        internal bool AllowGeneratedQuiet { get; set; }
        internal bool CanUseQuiet => Enabled && Entry.UninstallerEntry.CanUseQuietCommand(AllowGeneratedQuiet);
        internal string Caption => CanUninstall ? Entry.UninstallerEntry.DisplayName
            : $"{Entry.UninstallerEntry.DisplayName} ({Reason})";

        private string Reason => Entry.CurrentStatus == UninstallStatus.Invalid &&
            !Entry.UninstallerEntry.CanUninstallInteractively && !string.IsNullOrWhiteSpace(Entry.UninstallerEntry.QuietUninstallString)
            ? UninstallTools.Properties.Localisation.UninstallError_NoInteractiveCommand
            : Entry.CurrentStatus.GetLocalisedName();
    }

    internal event EventHandler? ChoicesChanged;

    internal static string Caption(string name) =>
        Captions.GetString(name + ".Text", CultureInfo.CurrentUICulture) ?? name;

    internal UninstallConfirmation()
    {
        var enabled = new ModelColumn<Choice>
        {
            Text = Caption("olvColumnEnabled"), Width = LogicalToDeviceUnits(112),
            Value = row => row.Enabled, CanCheck = row => row.CanUninstall,
            SetChecked = (row, value) => { row.Enabled = value; ChoicesChanged?.Invoke(this, EventArgs.Empty); }
        };
        var quiet = new ModelColumn<Choice>
        {
            Text = Caption("olvColumnQuiet"), Width = LogicalToDeviceUnits(100),
            Value = row => row.CanUseQuiet && row.Entry.IsSilentPossible,
            CanCheck = row => row.CanUseQuiet && row.Entry.UninstallerEntry.CanUninstallInteractively,
            SetChecked = (row, value) => { row.Entry.IsSilentPossible = value; ChoicesChanged?.Invoke(this, EventArgs.Empty); }
        };
        _list.AccessibleName = Caption("olvColumnName");
        _list.AllColumns.Add(new() { Text = _list.AccessibleName, Width = LogicalToDeviceUnits(300), Value = row => row.Caption });
        _list.AllColumns.Add(enabled);
        _list.AllColumns.Add(quiet);
        _list.AllColumns.Add(new() { Text = Caption("olvColumnInstallLocation"), MinimumWidth = LogicalToDeviceUnits(180),
            FillsFreeSpace = true, Value = row => row.Entry.UninstallerEntry.InstallLocation });
        _list.RebuildColumns();
        _list.KeyDown += MoveSelection;
        var sort = new Button
        {
            AutoSize = true, Dock = DockStyle.Right, Text = Caption("buttonSmartSort"),
            Padding = new Padding(10, 2, 10, 2), UseVisualStyleBackColor = true
        };
        var instructions = new Label
        {
            Text = Caption("labelInfo"), Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
            AutoEllipsis = true, UseMnemonic = false
        };
        var footer = new Panel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(56), Padding = new Padding(4, 8, 0, 0) };
        footer.Controls.Add(instructions);
        footer.Controls.Add(sort);
        sort.Click += (_, _) => SortByTask();
        Controls.Add(_list);
        Controls.Add(footer);
    }

    internal IReadOnlyList<Choice> Choices => _list.Objects;
    internal IEnumerable<BulkUninstallEntry> Selected => Choices.Where(row => row.Enabled && row.CanUninstall).Select(row => row.Entry);

    internal void SetEntries(IEnumerable<ApplicationUninstallerEntry> targets, bool quiet, bool allowProtected,
        bool initialize, bool sort, bool allowGeneratedQuiet = true)
    {
        var pending = new HashSet<ApplicationUninstallerEntry>(targets, ReferenceEqualityComparer.Instance);
        var rows = new List<Choice>(pending.Count);
        if (!initialize)
        {
            foreach (var previous in Choices)
            {
                var app = previous.Entry.UninstallerEntry;
                if (!pending.Remove(app)) continue;
                var requestQuiet = quiet && app.CanUseQuietCommand(allowGeneratedQuiet);
                var status = Status(app, allowProtected, requestQuiet);
                if (previous.Entry.CurrentStatus == status)
                {
                    rows.Add(previous);
                    continue;
                }

                // A change in protection requires a fresh selection. A quiet-only row
                // cannot switch modes, so retain the explicitly requested quiet action.
                var quietOnly = requestQuiet && !app.CanUninstallInteractively;
                rows.Add(new Choice(new BulkUninstallEntry(app, quietOnly, status)) { Enabled = false });
            }
        }
        foreach (var app in pending)
        {
            var requestQuiet = quiet && app.CanUseQuietCommand(allowGeneratedQuiet);
            var status = Status(app, allowProtected, requestQuiet);
            rows.Add(new Choice(new BulkUninstallEntry(app, requestQuiet, status)));
        }

        foreach (var row in rows)
        {
            row.AllowGeneratedQuiet = allowGeneratedQuiet;
            if (!row.Entry.UninstallerEntry.CanUseQuietCommand(allowGeneratedQuiet))
                row.Entry.IsSilentPossible = false;
        }

        if (initialize && sort) rows = AppUninstaller.SortIntelligently(rows, row => row.Entry).ToList();
        _list.SetObjects(rows);
        ChoicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private static UninstallStatus Status(ApplicationUninstallerEntry app, bool allowProtected, bool requestQuiet) =>
        !app.IsValid || (!app.CanUninstallInteractively && !requestQuiet) ? UninstallStatus.Invalid :
        app.IsProtected && !allowProtected ? UninstallStatus.Protected : UninstallStatus.Waiting;

    private void SortByTask() =>
        _list.SetObjects(AppUninstaller.SortIntelligently(Choices, row => row.Entry).ToList());

    private void MoveSelection(object? sender, KeyEventArgs args)
    {
        if (!args.Alt || args.KeyCode is not (Keys.Up or Keys.Down) || _list.SelectedObjects.Count != 1) return;
        var selected = _list.SelectedObjects;
        var index = _list.Rows.IndexOf(selected[0]);
        _list.Rows.Move(selected, Math.Clamp(index + (args.KeyCode == Keys.Up ? -1 : 2), 0, Choices.Count));
        _list.Rebuild();
        args.SuppressKeyPress = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _list.Dispose();
        base.Dispose(disposing);
    }
}
