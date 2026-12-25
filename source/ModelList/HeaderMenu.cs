using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ModelList;

internal sealed partial class ModelListView<T>
{
    private readonly Dictionary<ModelColumn<T>, string> _captions = [];
    private readonly Dictionary<ModelColumn<T>, Rectangle> _headers = [];

    private void UpdateHeaders()
    {
        foreach (ModelColumn<T> column in Columns)
        {
            if (!_captions.TryGetValue(column, out var caption))
                _captions.Add(column, caption = column.Text ?? string.Empty);
            var indicator = Rows.GetFilter(column) == null ? string.Empty : " •";
            if (Rows.Primary == column && Rows.Direction != SortOrder.None)
                indicator += Rows.Direction == SortOrder.Ascending ? " ▲" : " ▼";
            var text = caption + indicator;
            if (column.Text != text) column.Text = text;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int ContextMenu = 0x007B;
        if (m.Msg == ContextMenu && m.LParam != -1 && HeaderStyle == ColumnHeaderStyle.Clickable)
        {
            var point = PointToClient(Cursor.Position);
            foreach (var (column, bounds) in _headers)
            {
                if (!column.IsVisible || !bounds.Contains(point)) continue;
                ShowHeaderMenu(column, point);
                return;
            }
        }
        base.WndProc(ref m);
    }

    private ContextMenuStrip? _menu;
    private CheckedListBox? _choices;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu?.Dispose();
            _choices?.Dispose();
            // Hidden columns have no native owner, but still own resources.
            foreach (var column in AllColumns) column.Dispose();
            AllColumns.Clear();
            _empty.Dispose();
            _textFont.Dispose();
            _rowSpacing.Dispose();
        }
        base.Dispose(disposing);
    }

    internal void ShowColumns() => ShowHeaderMenu(null, new Point(0, 0));

    private void ShowHeaderMenu(ModelColumn<T>? active, Point point)
    {
        var menu = CreateHeaderMenu(active);
        if (menu.Items.Count == 0) menu.Dispose();
        else menu.Show(this, point);
    }

    internal ContextMenuStrip CreateHeaderMenu(ModelColumn<T>? active)
    {
        _menu?.Dispose();
        var menu = _menu = new ContextMenuStrip { Font = Font };
        if (active is { CanFilter: true } && Rows.Source.Count != 0)
        {
            var filter = new ToolStripMenuItem("▼  " + _captions.GetValueOrDefault(active, active.Text));
            // A WinForms menu item needs a child before it can open. Delay
            // collecting and sorting column values until the first expansion.
            var placeholder = new ToolStripMenuItem { Enabled = false };
            filter.DropDownItems.Add(placeholder);
            filter.DropDownOpening += LoadFilters;
            menu.Items.Add(filter);

            void LoadFilters(object? sender, EventArgs args)
            {
                filter.DropDownOpening -= LoadFilters;
                placeholder.Dispose();
                PopulateFilters(filter, active);
            }
            menu.Items.Add(new ToolStripSeparator());
        }
        foreach (var column in AllColumns)
        {
            var item = new ToolStripMenuItem(_captions.GetValueOrDefault(column, column.Text))
            {
                Padding = new Padding(Pixels(6)),
                Checked = column.IsVisible,
                Enabled = column.Hideable && column != AllColumns[0]
            };
            item.Click += (_, _) =>
            {
                RememberOrder();
                column.IsVisible = !column.IsVisible;
                RebuildColumns();
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    private void PopulateFilters(ToolStripMenuItem menu, ModelColumn<T> column)
    {
        var allowed = Rows.GetFilter(column);
        _choices?.Dispose();
        var choices = _choices = new CheckedListBox
        {
            CheckOnClick = true,
            IntegralHeight = true,
            HorizontalScrollbar = true,
            Size = new Size(Pixels(280), Pixels(240))
        };
        var values = Rows.Source.Select(column.TextFor).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        foreach (var value in values)
            choices.Items.Add(value.Length == 0 ? "∅" : value, allowed?.Contains(value) ?? true);

        void Apply(HashSet<string>? filter)
        {
            Rows.SetFilter(column, filter);
            Rebuild();
        }

        var select = new ToolStripMenuItem("☑  /  ☐");
        select.Click += (_, _) =>
        {
            var check = choices.CheckedItems.Count != values.Length;
            choices.BeginUpdate();
            try
            {
                for (var i = 0; i < values.Length; i++) choices.SetItemChecked(i, check);
            }
            finally { choices.EndUpdate(); }
        };
        menu.DropDownItems.Add(new ToolStripControlHost(choices));
        // Keep the popup open for multi-select. Only commit on the explicit apply action.
        menu.DropDown.Closing += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && select.Selected) e.Cancel = true;
        };
        menu.DropDownItems.Add(select);
        menu.DropDownItems.Add("✓  OK", null, (_, _) =>
        {
            var checkedValues = choices.CheckedIndices.Cast<int>().Select(i => values[i]).ToHashSet(StringComparer.Ordinal);
            Apply(checkedValues.Count == values.Length ? null : checkedValues);
        });
        menu.DropDownItems.Add("↺  " + _captions.GetValueOrDefault(column, column.Text), null, (_, _) => Apply(null));
    }
}
