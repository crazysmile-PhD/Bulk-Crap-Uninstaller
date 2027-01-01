using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ModelList;

internal sealed partial class ModelListView<T>
{
    private int Pixels(int value) => LogicalToDeviceUnits(value);

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        base.OnDrawColumnHeader(e);
        if (e.Header is not ModelColumn<T> column) return;
        _headers[column] = e.Bounds;
        if (SystemInformation.HighContrast)
        {
            e.DrawDefault = true;
            return;
        }
        var header = e.Bounds;
        using (var background = new SolidBrush(Color.FromArgb(239, 243, 248)))
            e.Graphics.FillRectangle(background, header);
        using (var line = new Pen(Color.FromArgb(211, 220, 232)))
        {
            e.Graphics.DrawLine(line, header.Right - 1, header.Top, header.Right - 1, header.Bottom);
            e.Graphics.DrawLine(line, header.Left, header.Bottom - 1, header.Right, header.Bottom - 1);
        }
        header.Inflate(-Pixels(8), 0);
        TextRenderer.DrawText(e.Graphics, column.Text, Font, header, Color.FromArgb(36, 52, 76),
            (column.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left) |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        base.OnDrawSubItem(e);
        if (e.Item?.Tag is not T row || e.Header is not ModelColumn<T> column || e.SubItem == null)
        {
            e.DrawDefault = true;
            return;
        }
        var selected = RowChecks ? Rows.IsChecked(row) : e.Item.Selected && (Focused || !HideSelection);
        var highContrast = SystemInformation.HighContrast;
        var textColor = selected ? highContrast ? SystemColors.HighlightText : Color.FromArgb(12, 48, 87) : e.Item.ForeColor;
        var background = selected ? highContrast ? SystemColors.Highlight : Color.FromArgb(222, 238, 255) : e.Item.BackColor;
        var bounds = e.Bounds;
        if (e.ColumnIndex == 0) bounds.Width = column.Width;
        if (bounds.Width <= 0) return;
        using (var brush = new SolidBrush(background)) e.Graphics.FillRectangle(brush, bounds);
        if (RowChecks && e.Item.Focused && Focused && e.ColumnIndex == 0)
            ControlPaint.DrawFocusRectangle(e.Graphics, bounds, textColor, background);
        if (column.PaintCell is { } paint)
        {
            paint(e.Graphics, bounds, row, textColor);
            return;
        }
        if (column.SetChecked != null)
        {
            if (column.CanCheck?.Invoke(row) == false)
                TextRenderer.DrawText(e.Graphics, "—", Font, bounds, textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine);
            else
                DrawCheck(e.Graphics, bounds, column.Value(row) is true);
            return;
        }
        if (e.ColumnIndex == 0)
        {
            if (RowChecks)
            {
                DrawCheck(e.Graphics, bounds with { Width = Pixels(CheckTarget) }, Rows.IsChecked(row));
                Inset(ref bounds, Pixels(CheckTarget));
            }
            if (RowImages is { } images && column.ImageIndexFor?.Invoke(row) is >= 0 and var imageIndex &&
                imageIndex < images.Images.Count)
            {
                var size = images.ImageSize;
                images.Draw(e.Graphics, bounds.Left + 1, bounds.Top + (bounds.Height - size.Height) / 2, imageIndex);
                Inset(ref bounds, size.Width + 1);
            }
        }
        if (column.FollowLink != null && !selected) textColor = SystemInformation.HighContrast ? SystemColors.HotTrack : Color.FromArgb(0, 76, 160);
        bounds.Inflate(-Pixels(8), 0);
        if (bounds.Width <= 0) return;
        var align = column.TextAlign switch
        {
            HorizontalAlignment.Right => TextFormatFlags.Right,
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            _ => TextFormatFlags.Left
        };
        TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font, bounds, textColor, align |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private static void Inset(ref Rectangle bounds, int width)
    {
        bounds.X += width;
        bounds.Width -= width;
    }

    private void DrawCheck(Graphics graphics, Rectangle bounds, bool value)
    {
        var size = Math.Min(Pixels(20), Math.Min(bounds.Width, bounds.Height) - 2);
        if (size <= 0) return;
        var box = new Rectangle(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size);
        if (SystemInformation.HighContrast)
        {
            ControlPaint.DrawCheckBox(graphics, box, value ? ButtonState.Checked : ButtonState.Normal);
            return;
        }

        var fill = value ? Color.FromArgb(9, 83, 157) : Color.White;
        using (var brush = new SolidBrush(fill)) graphics.FillRectangle(brush, box);
        using (var edge = new Pen(value ? Color.White : Color.FromArgb(80, 97, 119), Pixels(1)))
            graphics.DrawRectangle(edge, box);
        if (!value) return;
        using var mark = new Pen(Color.White, Pixels(2));
        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.DrawLine(mark, box.X + size * .2f, box.Y + size * .5f, box.X + size * .42f, box.Y + size * .72f);
        graphics.DrawLine(mark, box.X + size * .42f, box.Y + size * .72f, box.X + size * .82f, box.Y + size * .28f);
        graphics.SmoothingMode = smoothing;
    }

    private CellEventArgs<T>? HitCell(Point location)
    {
        var hit = HitTest(location);
        if (hit.Item?.Tag is not T model || hit.SubItem == null) return null;
        var index = hit.Item.SubItems.IndexOf(hit.SubItem);
        if (index < 0 || index >= Columns.Count) return null;
        return new CellEventArgs<T>(model, (ModelColumn<T>)Columns[index], location);
    }

    private bool IsRowCheck(CellEventArgs<T> cell)
    {
        if (!RowChecks || cell.Column.Index != 0) return false;
        var index = Rows.IndexOf(cell.Model);
        if (index < 0) return false;
        var x = cell.Location.X - (_headers.TryGetValue(cell.Column, out var header)
            ? header.Left : GetItemRect(index).X);
        return x >= 0 && x < Pixels(CheckTarget);
    }

    private CellEventArgs<T>? _pressed;
    private (CellEventArgs<T> Cell, bool Toggled)? _firstClick;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.Clicks == 1) _firstClick = null;
        var cell = HitCell(e.Location);
        ApplyPendingFilter();
        if (cell != null && Rows.IndexOf(cell.Model) < 0) cell = null;
        _pressed = e.Button == MouseButtons.Left && e.Clicks == 1 ? cell : null;
        if (e.Button == MouseButtons.Right && cell != null) CellRightClick?.Invoke(this, cell);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var pressed = _pressed;
        _pressed = null;
        if (e.Button != MouseButtons.Left || pressed == null || HitCell(e.Location) is not { } cell ||
            !ReferenceEquals(pressed.Model, cell.Model) || pressed.Column != cell.Column ||
            IsRowCheck(cell) != IsRowCheck(pressed)) return;
        if (IsRowCheck(cell) || (CheckOnRowClick && RowChecks && !cell.Column.HandlesClick &&
            cell.Column.FollowLink == null &&
            cell.Column.PaintCell == null && cell.Column.SetChecked == null && ModifierKeys == Keys.None))
        {
            // A double click includes the first mouse-up. Only undo an implicit
            // row toggle, never a deliberate hit on the check target itself.
            if (!IsRowCheck(cell) && CellDoubleClick != null) _firstClick = (cell, true);
            ToggleCheck(cell.Model);
        }
        else if (cell.Column.SetChecked != null)
        {
            cell.Column.Toggle(cell.Model);
            RefreshObjects([cell.Model]);
        }
        else if (ModifierKeys == Keys.None)
        {
            if (CellDoubleClick != null) _firstClick = (cell, false);
            cell.Column.FollowLink?.Invoke(cell.Model);
            CellClick?.Invoke(this, cell);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var first = _firstClick;
        _firstClick = null;
        if (e.Button != MouseButtons.Left || HitCell(e.Location) is not { } cell ||
            IsRowCheck(cell) || cell.Column.HandlesClick || cell.Column.SetChecked != null || cell.Column.FollowLink != null ||
            cell.Column.PaintCell != null) return;
        // A refresh may replace the row at the same mouse coordinates.
        if (first is not { } click || !ReferenceEquals(click.Cell.Model, cell.Model) ||
            click.Cell.Column != cell.Column) return;
        if (click.Toggled) ToggleCheck(cell.Model);
        CellDoubleClick?.Invoke(this, cell);
    }

    private void ToggleCheck(T model)
    {
        if (!Rows.Toggle(model)) return;
        Invalidate();
        ChecksChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ApplyPendingFilter();
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.KeyData == Keys.Space && RowChecks && SelectedIndices.Count > 0)
        {
            foreach (var model in SelectedObjects) Rows.Toggle(model);
            Invalidate();
            ChecksChanged?.Invoke(this, EventArgs.Empty);
            e.SuppressKeyPress = true;
        }
        else if ((e.KeyData == Keys.Space || e.KeyData == (Keys.Shift | Keys.Space)) &&
                 Columns.OfType<ModelColumn<T>>().Where(c => c.SetChecked != null).ElementAtOrDefault(e.Shift ? 1 : 0) is { } column)
        {
            var models = SelectedObjects;
            foreach (var model in models) column.Toggle(model);
            RefreshObjects(models);
            e.SuppressKeyPress = true;
        }
        else if (e.KeyData == (Keys.Control | Keys.C) && SelectedIndices.Count > 0)
        {
            var ordered = Columns.Cast<ModelColumn<T>>().OrderBy(c => c.DisplayIndex).ToArray();
            var content = string.Join(Environment.NewLine,
                SelectedObjects.Select(row => string.Join('\t', ordered.Select(c => c.TextFor(row)))));
            try { if (content.Length > 0) Clipboard.SetText(content); }
            catch (ExternalException) { System.Media.SystemSounds.Beep.Play(); }
            e.SuppressKeyPress = true;
        }
    }

    private bool _dragging;

    protected override void OnItemDrag(ItemDragEventArgs e)
    {
        base.OnItemDrag(e);
        if (!CanReorderRows || e.Button != MouseButtons.Left || SelectedIndices.Count == 0) return;
        _pressed = null;
        _dragging = true;
        try { DoDragDrop(new DataObject(), DragDropEffects.Move); }
        finally { _dragging = false; InsertionMark.Index = -1; }
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        if (!_dragging) return;
        drgevent.Effect = DragDropEffects.Move;
        var point = PointToClient(new Point(drgevent.X, drgevent.Y));
        var index = InsertionMark.NearestIndex(point);
        if (index < 0) index = Items.Count - 1;
        if (index < 0) return;
        var bounds = GetItemRect(index);
        InsertionMark.AppearsAfterItem = point.Y >= bounds.Top + bounds.Height / 2;
        InsertionMark.Index = index;
        if (point.Y < bounds.Height) EnsureVisible(Math.Max(0, index - 1));
        else if (point.Y > ClientSize.Height - bounds.Height) EnsureVisible(Math.Min(index + 1, Items.Count - 1));
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (!_dragging || InsertionMark.Index < 0) return;
        Rows.Move(SelectedObjects, InsertionMark.Index + (InsertionMark.AppearsAfterItem ? 1 : 0));
        Rebuild();
    }
}
