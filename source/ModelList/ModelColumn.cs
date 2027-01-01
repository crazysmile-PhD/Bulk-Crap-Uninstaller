using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace ModelList;

internal sealed class ModelColumn<T> : ColumnHeader where T : class
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, object?> Value { get; set; } = static row => row;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object?, string?>? Format { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, object?>? GroupBy { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object?, string?>? GroupTitle { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, int>? ImageIndexFor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<T, bool>? SetChecked { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, bool>? CanCheck { get; set; }

    internal void Toggle(T item)
    {
        if (SetChecked != null && CanCheck?.Invoke(item) != false) SetChecked(item, Value(item) is not true);
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<T>? FollowLink { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics, Rectangle, T, Color>? PaintCell { get; set; }
    [DefaultValue(false)]
    internal bool HandlesClick { get; set; }
    [DefaultValue(false)]
    internal bool FillsFreeSpace { get; set; }
    [DefaultValue(true)]
    internal bool Hideable { get; set; } = true;
    [DefaultValue(true)]
    internal bool IsAvailable { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreferredVisible { get; private set; } = true;
    [DefaultValue(true)]
    internal bool IsVisible
    {
        get => IsAvailable && PreferredVisible;
        set => PreferredVisible = value;
    }
    [DefaultValue(20)]
    internal int MinimumWidth { get; set; } = 20;
    [DefaultValue(8192)]
    internal int MaximumWidth { get; set; } = 8192;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int LastPosition { get; set; } = -1;
    [DefaultValue(true)]
    internal bool CanFilter { get; set; } = true;
    internal string TextFor(T row)
    {
        var value = Value(row);
        return (Format is null ? value?.ToString() : Format(value)) ?? string.Empty;
    }

    internal object? SortValue(T row)
    {
        var value = Value(row);
        return value is null or IComparable ? value : Format?.Invoke(value) ?? value.ToString();
    }

    internal object? GroupValue(T row) => GroupBy is null ? SortValue(row) : GroupBy(row);

    internal string TitleFor(object? key) => GroupTitle?.Invoke(key) ?? key?.ToString() ?? string.Empty;
}

internal sealed class CellEventArgs<T>(T model, ModelColumn<T> column, Point location) : EventArgs where T : class
{
    internal T Model { get; } = model;
    internal ModelColumn<T> Column { get; } = column;
    internal Point Location { get; } = location;
}
