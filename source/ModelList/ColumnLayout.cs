using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace ModelList;

// Keep the previous XML field names so user column layouts survive an upgrade.
// Read just the scalar data. No type information from the file is interpreted.
internal sealed partial class ModelListView<T>
{
    private bool _resizing;

    internal void RememberOrder()
    {
        foreach (ModelColumn<T> column in Columns) column.LastPosition = column.DisplayIndex;
    }

    internal byte[] SaveState()
    {
        RememberOrder();
        var root = new XElement("ObjectListViewState",
            new XElement("VersionNumber", 1),
            new XElement("NumberOfColumns", AllColumns.Count),
            new XElement("CurrentView", "Details"),
            new XElement("SortColumn", Rows.Primary == null ? -1 : AllColumns.IndexOf(Rows.Primary)),
            new XElement("LastSortOrder", Rows.Direction),
            new XElement("IsShowingGroups", ShowGroups),
            new XElement("ColumnIsVisible", AllColumns.Select(column => new XElement("boolean", column.IsVisible))),
            new XElement("ColumnDisplayIndicies", AllColumns.Select(column => new XElement("int", column.LastPosition))),
            new XElement("ColumnWidths", AllColumns.Select(column => new XElement("int", column.Width))));
        using var buffer = new MemoryStream();
        root.Save(buffer, SaveOptions.DisableFormatting);
        return buffer.ToArray();
    }

    internal bool RestoreState(byte[] state)
    {
        if (state.Length is 0 or > 65536 || AllColumns.Count == 0) return false;
        XElement root;
        try
        {
            using var buffer = new MemoryStream(state, false);
            using var reader = XmlReader.Create(buffer, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 65536,
                XmlResolver = null
            });
            root = XElement.Load(reader);
        }
        catch (XmlException) { return false; }

        var count = AllColumns.Count;
        var visible = root.Element("ColumnIsVisible")?.Elements().ToArray();
        var widths = root.Element("ColumnWidths")?.Elements().ToArray();
        var order = root.Element("ColumnDisplayIndicies")?.Elements().ToArray();
        if (root.Name != "ObjectListViewState" ||
            !int.TryParse(root.Element("NumberOfColumns")?.Value, CultureInfo.InvariantCulture, out var n) || n != count ||
            !int.TryParse(root.Element("SortColumn")?.Value, CultureInfo.InvariantCulture, out var sort) || sort < -1 || sort >= count ||
            !bool.TryParse(root.Element("IsShowingGroups")?.Value, out var groups) ||
            !Enum.TryParse<SortOrder>(root.Element("LastSortOrder")?.Value, out var direction) || !Enum.IsDefined(direction) ||
            visible?.Length != count || widths?.Length != count || order?.Length != count) return false;

        var layout = new (bool Visible, int Width, int Position)[count];
        for (var i = 0; i < count; i++)
        {
            ref var item = ref layout[i];
            if (!bool.TryParse(visible[i].Value, out item.Visible) ||
                !int.TryParse(widths[i].Value, CultureInfo.InvariantCulture, out item.Width) ||
                !int.TryParse(order[i].Value, CultureInfo.InvariantCulture, out item.Position) ||
                item.Position < -1 || item.Position >= count || item.Width < 0) return false;
        }

        for (var i = 0; i < count; i++)
        {
            var column = AllColumns[i];
            column.FillsFreeSpace = false;
            column.IsVisible = layout[i].Visible || i == 0 || !column.Hideable;
            column.LastPosition = layout[i].Position;
            column.Width = Math.Clamp(layout[i].Width, column.MinimumWidth, column.MaximumWidth);
        }
        Rows.Primary = sort < 0 ? null : AllColumns[sort];
        Rows.Direction = direction;
        ShowGroups = groups;
        RebuildColumns();
        return true;
    }

    internal void RebuildColumns()
    {
        if (AllColumns.Count == 0) return;
        AllColumns[0].IsVisible = true;
        var visible = AllColumns.Where(column => column.IsVisible).ToArray();
        foreach (var column in AllColumns)
            if (!column.IsVisible) Rows.SetFilter(column, null);
        _resizing = true;
        try
        {
            Columns.Clear();
            Columns.AddRange(visible);
            var index = 0;
            foreach (var column in visible.OrderBy(column => column.LastPosition < 0 ? column.Index : column.LastPosition))
                column.DisplayIndex = index++;
        }
        finally { _resizing = false; }
        FitColumns();
        Rebuild();
    }

    internal void SizeToContents()
    {
        // The native auto-sizer cannot see offscreen virtual rows.
        foreach (ModelColumn<T> column in Columns)
        {
            var width = TextRenderer.MeasureText(column.Text, Font).Width + 26;
            var extra = 12 + (column.Index == 0 ? (RowChecks ? Pixels(CheckTarget) : 0) + (RowImages?.ImageSize.Width ?? 0) : 0);
            foreach (var row in Rows.Visible)
                width = Math.Max(width, TextRenderer.MeasureText(column.TextFor(row), Font).Width + extra);
            column.Width = Math.Clamp(width, column.MinimumWidth, column.MaximumWidth);
        }
    }

    protected override void OnColumnWidthChanging(ColumnWidthChangingEventArgs e)
    {
        base.OnColumnWidthChanging(e);
        if (e.ColumnIndex < 0 || e.ColumnIndex >= Columns.Count || _resizing) return;
        var column = (ModelColumn<T>)Columns[e.ColumnIndex];
        column.FillsFreeSpace = false;
        var width = Math.Clamp(e.NewWidth, column.MinimumWidth, column.MaximumWidth);
        if (e.NewWidth == width) return;
        e.NewWidth = width;
        e.Cancel = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        FitColumns();
        UpdateEmptyMessage();
    }

    protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e)
    {
        base.OnColumnWidthChanged(e);
        FitColumns();
    }

    private void FitColumns()
    {
        if (_resizing || ClientSize.Width == 0 || !IsHandleCreated) return;
        ModelColumn<T>? fill = null;
        var remaining = ClientSize.Width - 2;
        foreach (ModelColumn<T> column in Columns)
        {
            if (column.FillsFreeSpace) fill = column;
            else remaining -= column.Width;
        }
        if (fill == null) return;
        _resizing = true;
        try { fill.Width = Math.Clamp(remaining, fill.MinimumWidth, fill.MaximumWidth); }
        finally { _resizing = false; }
    }
}
