#nullable enable
using System;
using System.Drawing;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Forms;

internal sealed class InventorySearch : Panel
{
    private readonly TextBox _field;
    private readonly CheckBox _filters;
    private readonly Label _title;
    private readonly Button _clear;
    private readonly Font _titleFont;
    private readonly Font _inputFont;
    private Rectangle _outline;

    internal InventorySearch(TextBox field, CheckBox filters, string title, string clear)
    {
        SuspendLayout();
        DoubleBuffered = true;
        BackColor = SystemColors.Window;
        _field = field;
        _filters = filters;
        _titleFont = new Font(Font.FontFamily, Math.Max(15, Font.SizeInPoints), FontStyle.Bold);
        _inputFont = new Font(Font.FontFamily, Math.Max(10.5f, Font.SizeInPoints));
        _title = new Label { Text = title, AutoSize = true, Font = _titleFont, UseMnemonic = false };
        _field.Font = _inputFont;
        _field.BorderStyle = BorderStyle.None;
        _field.TabIndex = 0;
        _filters.Font = _inputFont;
        _filters.TabIndex = 2;
        _clear = new Button
        {
            Text = '×'.ToString(),
            AccessibleName = clear,
            Font = _titleFont,
            FlatStyle = FlatStyle.Flat,
            TabIndex = 1,
            Visible = field.TextLength > 0
        };
        _clear.FlatAppearance.BorderSize = 0;
        _clear.Click += (_, _) => { _field.Clear(); _field.Focus(); };
        _field.TextChanged += (_, _) => _clear.Visible = _field.TextLength > 0;
        _field.GotFocus += (_, _) => Invalidate();
        _field.LostFocus += (_, _) => Invalidate();
        Controls.AddRange([_title, _field, _clear, _filters]);
        ResumeLayout();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_field == null || _clear == null) return;
        int ScaleByDpi(int value) => LogicalToDeviceUnits(value);
        var margin = ScaleByDpi(14);
        var buttonHeight = Math.Max(ScaleByDpi(42), _field.PreferredHeight + ScaleByDpi(14));
        var width = _filters.PreferredSize.Width + ScaleByDpi(26);
        var hasTitle = ClientSize.Width > _title.PreferredWidth + width + ScaleByDpi(480);
        _title.Visible = hasTitle;
        _title.Location = new Point(margin, (Height - _title.Height) / 2);
        Height = buttonHeight + ScaleByDpi(20);
        _filters.SetBounds(ClientSize.Width - width - margin, ScaleByDpi(10), width, buttonHeight);
        var left = hasTitle ? _title.Right + ScaleByDpi(32) : margin;
        _outline = new Rectangle(left, _filters.Top, Math.Max(0, _filters.Left - left - ScaleByDpi(10)), buttonHeight);
        _clear.SetBounds(_outline.Right - buttonHeight, _outline.Top + 1, buttonHeight - 1, buttonHeight - 2);
        _field.SetBounds(_outline.Left + buttonHeight, (Height - _field.PreferredHeight) / 2,
            Math.Max(0, _outline.Width - 2 * buttonHeight), _field.PreferredHeight);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_outline.Contains(e.Location)) _field.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var accent = _field.Focused ? SystemColors.Highlight : SystemColors.GrayText;
        using var border = new Pen(accent, LogicalToDeviceUnits(_field.Focused ? 2 : 1));
        e.Graphics.DrawRectangle(border, _outline);
        var x = _outline.Left + _outline.Height / 2;
        var y = _outline.Top + _outline.Height / 2;
        var unit = LogicalToDeviceUnits(2);
        using var icon = new Pen(accent, unit);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.DrawEllipse(icon, x - unit * 4, y - unit * 4, unit * 6, unit * 6);
        e.Graphics.DrawLine(icon, x + unit, y + unit, x + unit * 4, y + unit * 4);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _field.Dispose();
            _filters.Dispose();
            _title.Dispose();
            _clear.Dispose();
            _titleFont.Dispose();
            _inputFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
