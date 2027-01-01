using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;

namespace ModelList;

internal readonly record struct ColumnState(int Position, int Width, bool Fill);
internal sealed record ColumnLayout(int Sort, SortOrder Direction, ColumnState[] Columns);

[JsonSourceGenerationOptions(RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ColumnLayout))]
internal sealed partial class LayoutJson : JsonSerializerContext;

internal sealed partial class ModelListView<T>
{
    private bool _resizing;

    internal void RememberOrder()
    {
        var order = Columns.Cast<ModelColumn<T>>().OrderBy(c => c.DisplayIndex).ToList();
        // The native header only knows about active features. Reserve the other saved slots.
        foreach (var column in AllColumns.Where(c => !c.IsAvailable && c.PreferredVisible).OrderBy(c => c.LastPosition))
        {
            var position = column.LastPosition;
            order.Insert(position < 0 ? order.Count : Math.Min(position, order.Count), column);
        }
        for (var i = 0; i < order.Count; i++) order[i].LastPosition = i;
    }

    internal string SaveState() => Serialize(CaptureLayout());

    private static string Serialize(ColumnLayout layout) => JsonSerializer.Serialize(layout, LayoutJson.Default.ColumnLayout);

    internal ColumnLayout CaptureLayout()
    {
        RememberOrder();
        var layout = new ColumnState[AllColumns.Count];
        for (var i = 0; i < layout.Length; i++)
        {
            var column = AllColumns[i];
            var logicalWidth = (int)Math.Round(column.Width * 96d / DeviceDpi);
            layout[i] = new ColumnState(column.PreferredVisible ? column.LastPosition : -1, logicalWidth, column.FillsFreeSpace);
        }
        var sort = Rows.Primary == null ? -1 : AllColumns.IndexOf(Rows.Primary);
        return new ColumnLayout(sort, Rows.Direction, layout);
    }

    // When startup could not restore the layout, only apply edits relative to the
    // initial view. In particular, a fill column changes width on every window resize.
    internal string? SaveChanges(ColumnLayout initial, Func<string> readSaved)
    {
        var current = CaptureLayout();
        var sortChanged = initial.Sort != current.Sort || initial.Direction != current.Direction;
        var indices = Enumerable.Range(0, AllColumns.Count).ToArray();
        bool Resized(int i) => !current.Columns[i].Fill &&
            (initial.Columns[i].Fill || initial.Columns[i].Width != current.Columns[i].Width);
        var newFill = indices.Any(i => current.Columns[i].Fill && !initial.Columns[i].Fill);
        if (!sortChanged && !newFill && !indices.Any(i => Resized(i) ||
            initial.Columns[i].Position != current.Columns[i].Position)) return null;

        var saved = ReadLayout(readSaved());
        if (saved == null) return Serialize(current);

        int[] Order(ColumnLayout layout) => indices.Where(i => layout.Columns[i].Position >= 0)
            .OrderBy(i => layout.Columns[i].Position).ToArray();
        var before = Order(initial);
        var after = Order(current);
        var order = Order(saved).ToList();
        order.RemoveAll(i => before.Contains(i) && !after.Contains(i));
        foreach (var i in after.Except(before))
            if (!order.Contains(i)) order.Insert(Math.Min(current.Columns[i].Position, order.Count), i);

        // Reorder only if the user moved surviving columns. Keep slots belonging
        // to columns present only in the recovered layout.
        if (!before.Intersect(after).SequenceEqual(after.Intersect(before)))
        {
            var moved = after.Intersect(order).ToArray();
            var next = 0;
            for (var slot = 0; slot < order.Count; slot++)
                if (after.Contains(order[slot])) order[slot] = moved[next++];
        }

        foreach (var i in indices)
        {
            var original = saved.Columns[i];
            saved.Columns[i] = new ColumnState(order.IndexOf(i),
                Resized(i) ? current.Columns[i].Width : original.Width,
                newFill ? current.Columns[i].Fill : original.Fill && !Resized(i));
        }
        if (sortChanged) saved = saved with { Sort = current.Sort, Direction = current.Direction };
        return Serialize(saved);
    }

    private ColumnLayout? ReadLayout(string? state)
    {
        var count = AllColumns.Count;
        if (state is null or { Length: 0 or > 65536 } || count == 0) return null;
        ColumnLayout? layout;
        try { layout = JsonSerializer.Deserialize(state, LayoutJson.Default.ColumnLayout); }
        catch (JsonException) { return null; }
        if (layout?.Columns == null || layout.Columns.Length != count ||
            layout.Sort < -1 || layout.Sort >= count || !Enum.IsDefined(layout.Direction)) return null;

        var visible = layout.Columns.Count(static c => c.Position >= 0);
        var positions = new bool[visible];
        var hasFill = false;
        for (var i = 0; i < count; i++)
        {
            var item = layout.Columns[i];
            if (item.Width is < 0 or > 32768 || item.Position < -1 || item.Position >= visible ||
                (item.Position < 0 && (i == 0 || !AllColumns[i].Hideable)) ||
                (item.Fill && hasFill)) return null;
            hasFill |= item.Fill;
            if (item.Position < 0) continue;
            if (positions[item.Position]) return null;
            positions[item.Position] = true;
        }
        return layout;
    }

    internal bool RestoreState(string? state)
    {
        var layout = ReadLayout(state);
        if (layout == null) return false;
        var count = AllColumns.Count;
        _resizing = true;
        try
        {
            for (var i = 0; i < count; i++)
            {
                var column = AllColumns[i];
                var item = layout.Columns[i];
                column.FillsFreeSpace = item.Fill;
                column.IsVisible = item.Position >= 0;
                column.LastPosition = item.Position;
                column.Width = Math.Clamp(LogicalToDeviceUnits(item.Width), column.MinimumWidth, column.MaximumWidth);
            }
        }
        finally { _resizing = false; }
        Rows.Primary = layout.Sort < 0 ? null : AllColumns[layout.Sort];
        Rows.Direction = layout.Direction;
        RebuildColumns();
        return true;
    }

    internal void SetColumnAvailable(ModelColumn<T> column, bool available)
    {
        if (column.IsAvailable == available) return;
        RememberOrder();
        column.IsAvailable = available;
        RebuildColumns();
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
