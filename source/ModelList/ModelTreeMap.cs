using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ModelList;

internal sealed class ModelTreeMap<T> : Control where T : class
{
    private readonly TreeMapLayout<T> _layout = new();
    private readonly HashSet<T> _selected = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Color, List<Rectangle>> _regions = [];
    private readonly List<(int Index, Color Ink)> _labels = [];
    private int _active = -1;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, long> SizeFor { get; set; } = static _ => 0;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string EmptyMessage { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, Color> ColorFor { get; set; } = static _ => SystemColors.Window;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<T, string> NameFor { get; set; } = static item => item.ToString() ?? string.Empty;

    internal event Action<T>? Highlighted;
    internal event Action? HighlightCleared;
    internal event Action<T, bool, Point?>? Activated;

    internal ModelTreeMap()
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = SystemColors.ControlDarkDark;
        AccessibleRole = AccessibleRole.Chart;
    }

    internal void Populate(IEnumerable<T> models)
    {
        var previous = ActiveModel;
        _layout.Load(models, SizeFor);
        Arrange(previous);
    }

    internal void Clear()
    {
        Highlight(-1);
        _layout.Clear();
        _regions.Clear();
        _labels.Clear();
        _selected.Clear();
        TabStop = false;
        AccessibleDescription = null;
        _active = -1;
        Invalidate();
    }

    internal void SetSelectedObjects(IEnumerable<T> models)
    {
        _selected.Clear();
        _selected.UnionWith(models);
        Invalidate();
    }

    private T? ActiveModel => _active >= 0 ? _layout.Tiles[_active].Model : null;

    private void Arrange(T? previous)
    {
        _active = -1;
        _layout.Arrange(ClientRectangle);
        TabStop = !_layout.Tiles.IsEmpty;
        AccessibleDescription = TabStop ? null : EmptyMessage;
        if (previous != null)
        {
            var tiles = _layout.Tiles;
            for (var i = 0; i < tiles.Length; i++)
            {
                if (!ReferenceEquals(previous, tiles[i].Model)) continue;
                Highlight(i);
                break;
            }
            if (_active < 0) HighlightCleared?.Invoke();
        }
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Arrange(ActiveModel);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_regions.Count > 32) _regions.Clear();
        foreach (var region in _regions.Values) region.Clear();
        _labels.Clear();
        var tiles = _layout.Tiles;
        if (tiles.IsEmpty && !string.IsNullOrEmpty(EmptyMessage))
        {
            e.Graphics.Clear(SystemColors.Window);
            TextRenderer.DrawText(e.Graphics, EmptyMessage, Font, ClientRectangle, SystemColors.WindowText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            return;
        }
        var highContrast = SystemInformation.HighContrast;
        var labelWidth = LogicalToDeviceUnits(86);
        var labelHeight = Font.Height + 4;
        for (var i = 0; i < tiles.Length; i++)
        {
            var (model, bounds) = tiles[i];
            if (!bounds.IntersectsWith(e.ClipRectangle)) continue;
            var selected = _selected.Contains(model);
            var fill = selected ? SystemColors.Highlight : highContrast ? SystemColors.Window : ColorFor(model);
            if (fill.IsEmpty) fill = SystemColors.Window;
            if (!_regions.TryGetValue(fill, out var region)) _regions.Add(fill, region = []);
            region.Add(bounds);
            if (bounds.Width >= labelWidth && bounds.Height >= labelHeight)
            {
                var ink = selected ? SystemColors.HighlightText : highContrast ? SystemColors.WindowText :
                    299 * fill.R + 587 * fill.G + 114 * fill.B < 128000 ? Color.White : Color.Black;
                _labels.Add((i, ink));
            }
        }

        using var brush = new SolidBrush(BackColor);
        foreach (var (color, rectangles) in _regions)
        {
            if (rectangles.Count == 0) continue;
            brush.Color = color;
            e.Graphics.FillRectangles(brush, CollectionsMarshal.AsSpan(rectangles));
        }
        foreach (var (index, ink) in _labels)
        {
            var (model, bounds) = tiles[index];
            TextRenderer.DrawText(e.Graphics, NameFor(model), Font, Rectangle.Inflate(bounds, -3, 0), ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        if (_active >= 0 && Focused) ControlPaint.DrawFocusRectangle(e.Graphics, tiles[_active].Bounds);
    }

    private void Highlight(int index)
    {
        if (index == _active) return;
        var tiles = _layout.Tiles;
        if (_active >= 0) Invalidate(tiles[_active].Bounds);
        _active = index;
        if (index < 0)
        {
            HighlightCleared?.Invoke();
            return;
        }
        Invalidate(tiles[index].Bounds);
        Highlighted?.Invoke(tiles[index].Model);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_active < 0 || !_layout.Tiles[_active].Bounds.Contains(e.Location))
            Highlight(_layout.HitTest(e.Location));
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button is not (MouseButtons.Left or MouseButtons.Right)) return;
        var index = _layout.HitTest(e.Location);
        if (index < 0) return;
        Focus();
        Highlight(index);
        Activated?.Invoke(_layout.Tiles[index].Model, ModifierKeys.HasFlag(Keys.Control),
            e.Button == MouseButtons.Right ? PointToScreen(e.Location) : null);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (_active < 0 && !_layout.Tiles.IsEmpty) Highlight(0);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var tiles = _layout.Tiles;
        if (e.Handled || tiles.IsEmpty) return;
        if (_active < 0 && (e.KeyCode is Keys.Enter or Keys.Space or Keys.Apps ||
                            (e.KeyCode == Keys.F10 && e.Shift)))
        {
            // A replacement tile must be announced before it can be activated.
            Highlight(0);
            e.SuppressKeyPress = true;
            return;
        }
        var index = Math.Max(0, _active);
        switch (e.KeyCode)
        {
            case Keys.Home: Highlight(0); break;
            case Keys.End: Highlight(tiles.Length - 1); break;
            case Keys.Up:
            case Keys.Left: Highlight(Math.Max(0, index - 1)); break;
            case Keys.Down:
            case Keys.Right: Highlight(Math.Min(tiles.Length - 1, index + 1)); break;
            case Keys.Space:
            case Keys.Enter: Activated?.Invoke(tiles[index].Model, e.Control, null); break;
            case Keys.Apps:
            case Keys.F10 when e.Shift:
                Activated?.Invoke(tiles[index].Model, e.Control, PointToScreen(tiles[index].Bounds.Location));
                break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }
}
