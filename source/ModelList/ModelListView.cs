using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ModelList;

internal sealed partial class ModelListView<T> : ListView where T : class
{
    private const int CacheCapacity = 256;
    private const int CheckTarget = 40;
    private readonly ImageList _rowSpacing = new();
    private readonly Font _textFont;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ImageList? RowImages { get; set; }
    private readonly Dictionary<int, ListViewItem> _cache = [];
    private readonly Label _empty = new()
    {
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleCenter,
        Visible = false
    };
    private bool _updating;
    private bool _pendingSelection;
    private Timer? _filterTimer;

    internal void ScheduleFilterRefresh()
    {
        if (Disposing || IsDisposed) return;
        if (_filterTimer == null)
        {
            _filterTimer = new Timer { Interval = 150 };
            _filterTimer.Tick += (_, _) => ApplyPendingFilter();
        }
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    internal void ApplyPendingFilter()
    {
        if (_updating || Disposing || IsDisposed || _filterTimer?.Enabled != true) return;
        Rebuild();
    }

    public ModelListView()
    {
        View = View.Details;
        DoubleBuffered = true;
        FullRowSelect = true;
        OwnerDraw = true;
        _textFont = new Font(Font.FontFamily, Math.Max(10.5f, Font.SizeInPoints), Font.Style);
        Font = _textFont;
        SetRowHeight();
        SmallImageList = _rowSpacing;
        Controls.Add(_empty);
    }

    private void SetRowHeight() => _rowSpacing.ImageSize =
        new Size(1, Math.Min(256, Math.Max(Pixels(CheckTarget), Font.Height + Pixels(10))));

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        SetRowHeight();
    }

    internal RowProjection<T> Rows { get; } = new();
    internal List<ModelColumn<T>> AllColumns { get; } = [];
    internal IReadOnlyList<T> Objects => Rows.Source;
    // Commands may run before the next Windows Forms timer tick.
    internal IReadOnlyList<T> FilteredObjects
    {
        get { ApplyPendingFilter(); return Rows.Visible; }
    }

    internal IReadOnlyCollection<T> CheckedObjects
    {
        get { ApplyPendingFilter(); return Rows.Checked; }
    }
    internal IReadOnlyList<T> SelectedObjects
    {
        get
        {
            ApplyPendingFilter();
            var result = new List<T>(SelectedIndices.Count);
            foreach (int index in SelectedIndices)
                if ((uint)index < (uint)Rows.Visible.Count) result.Add(Rows.Visible[index]);
            return result;
        }
    }

    [DefaultValue(false)]
    internal bool RowChecks
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            SetChecks([]);
        }
    }

    [DefaultValue(false)]
    internal bool Virtualize { get; set; }

    [DefaultValue(false)]
    internal bool CheckOnRowClick { get; set; }

    [DefaultValue(false)]
    internal bool CanReorderRows
    {
        get => AllowDrop;
        set => AllowDrop = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string? EmptyListMsg
    {
        get => _empty.Text;
        set
        {
            _empty.Text = value;
            UpdateEmptyMessage();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<T, ListViewItem>? FormatRow { get; set; }

    internal event EventHandler? ViewChanged;
    internal event EventHandler? SelectionChanged;
    internal event EventHandler? ChecksChanged;
    internal event EventHandler<CellEventArgs<T>>? CellClick;
    internal event EventHandler<CellEventArgs<T>>? CellDoubleClick;
    internal event EventHandler<CellEventArgs<T>>? CellRightClick;

    internal void SetObjects(IEnumerable<T> items, bool preserveState = false)
    {
        _firstClick = null;
        Rows.Replace(items, preserveState);
        Rebuild(preserveState);
    }

    internal void Rebuild(bool preserveState = true)
    {
        if (_updating || IsDisposed) return;
        _filterTimer?.Stop();
        var selection = preserveState ? SelectedObjects : [];
        var top = preserveState && IsHandleCreated && Items.Count > 0 ? TopItem?.Tag as T : null;
        _updating = true;
        BeginUpdate();
        try
        {
            SelectedIndices.Clear();
            if (VirtualMode) VirtualListSize = 0;
            else Items.Clear();
            Groups.Clear();
            _cache.Clear();
            Rows.Rebuild();
            VirtualMode = Virtualize && !ShowGroups;
            if (VirtualMode) VirtualListSize = Rows.Visible.Count;
            else PopulateItems();
            UpdateHeaders();
            FitColumns();
            UpdateEmptyMessage();
        }
        finally
        {
            EndUpdate();
            _updating = false;
        }
        SelectObjects(selection);
        if (top != null && Rows.IndexOf(top) is >= 0 and var index && !ShowGroups)
            TopItem = Items[index];
        ChecksChanged?.Invoke(this, EventArgs.Empty);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PopulateItems()
    {
        if (Rows.Visible.Count == 0) return;
        if (ShowGroups && Rows.Primary is { } column)
        {
            var groups = Rows.Visible.GroupBy(column.GroupValue);
            var ordered = Rows.Direction == SortOrder.Descending
                ? groups.OrderByDescending(group => group.Key)
                : groups.OrderBy(group => group.Key);
            var items = new ListViewItem[Rows.Visible.Count];
            foreach (var group in ordered)
            {
                var native = new ListViewGroup(column.TitleFor(group.Key));
                Groups.Add(native);
                foreach (var model in group)
                {
                    var item = CreateItem(model);
                    item.Group = native;
                    items[Rows.IndexOf(model)] = item;
                }
            }
            Items.AddRange(items);
        }
        else Items.AddRange(Rows.Visible.Select(CreateItem).ToArray());
    }

    private ListViewItem CreateItem(T model)
    {
        var item = new ListViewItem { Tag = model };
        FormatItem(model, item);
        return item;
    }

    private void FormatItem(T model, ListViewItem item)
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            var column = (ModelColumn<T>)Columns[i];
            var text = column.TextFor(model);
            if (i == 0)
            {
                item.Text = text;
            }
            else if (item.SubItems.Count <= i) item.SubItems.Add(text);
            else item.SubItems[i].Text = text;
        }
        FormatRow?.Invoke(model, item);
    }

    protected override void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
    {
        base.OnRetrieveVirtualItem(e);
        if ((uint)e.ItemIndex >= (uint)Rows.Visible.Count)
        {
            e.Item = new ListViewItem();
            return;
        }
        if (!_cache.TryGetValue(e.ItemIndex, out var item))
        {
            if (_cache.Count >= CacheCapacity) _cache.Clear();
            _cache[e.ItemIndex] = item = CreateItem(Rows.Visible[e.ItemIndex]);
        }
        e.Item = item;
    }

    internal void RefreshObjects(IEnumerable<T> items)
    {
        // A changed value can bring an invisible row back or remove a checked one.
        if (Rows.DependsOnValues) Rebuild();
        else Repaint(items);
    }

    // For background values not read by the free-text/advanced search predicate.
    internal void RefreshColumns(IEnumerable<T> items, params ModelColumn<T>[] columns)
    {
        if (columns.Any(Rows.UsesColumn)) Rebuild();
        else Repaint(items);
    }

    private void Repaint(IEnumerable<T> items)
    {
        if (VirtualMode)
        {
            _cache.Clear();
            Invalidate();
            return;
        }
        BeginUpdate();
        try
        {
            foreach (var item in items)
            {
                var index = Rows.IndexOf(item);
                if (index >= 0) FormatItem(item, Items[index]);
            }
        }
        finally { EndUpdate(); }
    }

    internal void SelectObjects(IEnumerable<T> items)
    {
        ApplyPendingFilter();
        var indexes = items.Select(Rows.IndexOf).Where(index => index >= 0).ToArray();
        _updating = true;
        try
        {
            SelectedIndices.Clear();
            foreach (var index in indexes) SelectedIndices.Add(index);
            if (indexes.Length != 0) Items[indexes[0]].Focused = true;
        }
        finally { _updating = false; }
        NotifySelection();
    }

    internal void EnsureModelVisible(T? model)
    {
        if (model != null && Rows.IndexOf(model) is >= 0 and var index) EnsureVisible(index);
    }

    internal void SetChecks(IEnumerable<T> items)
    {
        ApplyPendingFilter();
        _firstClick = null;
        Rows.SetChecks(items);
        Invalidate();
        ChecksChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        if (!_updating) NotifySelection();
    }

    private void NotifySelection()
    {
        if (!IsHandleCreated || _pendingSelection || Disposing || IsDisposed) return;
        _pendingSelection = true;
        BeginInvoke(() =>
        {
            _pendingSelection = false;
            if (!IsDisposed && !Disposing) SelectionChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    protected override void OnColumnClick(ColumnClickEventArgs e)
    {
        base.OnColumnClick(e);
        if (HeaderStyle == ColumnHeaderStyle.Clickable && e.Column >= 0)
        {
            var column = (ModelColumn<T>)Columns[e.Column];
            Rows.Direction = Rows.Primary == column && Rows.Direction == SortOrder.Ascending
                ? SortOrder.Descending : SortOrder.Ascending;
            Rows.Primary = column;
            Rebuild();
        }
    }

    private void UpdateEmptyMessage()
    {
        _empty.Visible = Rows.Visible.Count == 0 && _empty.Text.Length > 0;
        _empty.BackColor = BackColor;
        _empty.SetBounds(0, ClientSize.Height / 3, ClientSize.Width, ClientSize.Height / 3);
    }
}
