using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Klocman;
using Klocman.IO;
using Klocman.Resources;
using Klocman.Tools;
using UniversalUninstaller.Properties;

namespace UniversalUninstaller;

internal sealed class TargetList : UserControl
{
    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill, CheckBoxes = true, HideSelection = false, ShowNodeToolTips = true,
        DrawMode = TreeViewDrawMode.OwnerDrawText, ShowLines = false, FullRowSelect = true
    };
    private readonly ImageList _images = new() { ColorDepth = ColorDepth.Depth32Bit };
    private int SizeColumnWidth => LogicalToDeviceUnits(112);
    private bool _changing;
    private bool _sortBySize;
    private bool _descending;

    internal event EventHandler? SelectionChanged;
    internal string? CurrentPath => (_tree.SelectedNode?.Tag as RemovalItem)?.Info.FullName;

    internal TargetList()
    {
        var resources = new ComponentResourceManager(typeof(TargetList));
        string Caption(string key) => resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true
        };
        void ActionButton(string label, Action onClick)
        {
            var button = new Button
            {
                Text = label, MinimumSize = new Size(100, 40), AutoSize = true, Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(0, 0, 8, 8), UseVisualStyleBackColor = true
            };
            button.Click += (_, _) => onClick();
            actions.Controls.Add(button);
        }
        ActionButton(CommonStrings.SelectAll, () => SelectAll(true));
        ActionButton(CommonStrings.ClearSelection, () => SelectAll(false));
        ActionButton(Caption("ExpandAll"), _tree.ExpandAll);
        ActionButton(Caption("CollapseAll"), _tree.CollapseAll);

        var header = new Panel { Dock = DockStyle.Top, Height = 40 };
        var name = new Button { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        var size = new Button { Dock = DockStyle.Right, Width = 112 };
        void ShowOrder()
        {
            var arrow = _descending ? "  ↓" : "  ↑";
            name.Text = Caption("Name") + (_sortBySize ? string.Empty : arrow);
            size.Text = Caption("Size") + (_sortBySize ? arrow : string.Empty);
        }
        ShowOrder();
        name.Click += (_, _) => { Sort(false); ShowOrder(); };
        size.Click += (_, _) => { Sort(true); ShowOrder(); };
        header.Controls.Add(name);
        header.Controls.Add(size);

        _images.Images.Add(Resources.Folder_48x48);
        _images.Images.Add(Resources.Generic_Document);
        _images.Images.Add(Resources.Generic_Application);
        _tree.ImageList = _images;
        _tree.AccessibleName = Caption("Name");
        _tree.DrawNode += DrawEntry;
        _tree.AfterCheck += TreeAfterCheck;
        _tree.BeforeExpand += TreeBeforeExpand;
        _tree.AfterSelect += (_, _) => SelectionChanged?.Invoke(this, EventArgs.Empty);
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is RemovalItem { Info: FileInfo } && _tree.HitTest(e.Location).Location == TreeViewHitTestLocations.Label)
                OpenLocation();
        };
        _tree.NodeMouseClick += EnlargeCheckTarget;
        _tree.Resize += (_, _) => _tree.Invalidate();
        _tree.HandleCreated += (_, _) => ScaleRows();
        _tree.DpiChangedAfterParent += (_, _) => ScaleRows();
        Controls.Add(_tree);
        Controls.Add(header);
        Controls.Add(actions);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _tree.Dispose();
            _images.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ScaleRows()
    {
        _tree.ItemHeight = Math.Max(_tree.Font.Height + LogicalToDeviceUnits(12), LogicalToDeviceUnits(40));
        _tree.Indent = LogicalToDeviceUnits(28);
    }

    private void EnlargeCheckTarget(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.Node?.Tag is not RemovalItem) return;
        var region = _tree.HitTest(e.Location).Location;
        if (region == TreeViewHitTestLocations.Image ||
            (region == TreeViewHitTestLocations.Indent && e.X >= e.Node.Bounds.Left - LogicalToDeviceUnits(40)))
            e.Node.Checked = !e.Node.Checked;
    }

    internal static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes:N0} B" : FileSize.FromBytes(bytes).ToString();

    internal void Populate(RemovalItem root)
    {
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            var node = MakeNode(root);
            _tree.Nodes.Add(node);
            node.Expand();
            _tree.SelectedNode = node;
        }
        finally { _tree.EndUpdate(); }
    }

    private static TreeNode MakeNode(RemovalItem item)
    {
        var image = item.Info is DirectoryInfo ? 0 : WindowsTools.HasExecutableExtension(item.Info.Name) ? 2 : 1;
        var size = FormatSize(item.Bytes);
        var node = new TreeNode(item.Info.Name, image, image)
        {
            Tag = item, Checked = item.Selected, ToolTipText = $"{item.Info.FullName}  {size}"
        };
        if (item.Children.Count > 0) node.Nodes.Add(new TreeNode());
        return node;
    }

    private void TreeBeforeExpand(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node is { Tag: RemovalItem item } node) LoadChildren(node, item);
    }

    private void LoadChildren(TreeNode node, RemovalItem item)
    {
        if (node.Nodes.Count != 1 || node.Nodes[0].Tag != null) return;
        node.Nodes.Clear();
        var ordered = _sortBySize
            ? item.Children.OrderBy(x => x.Bytes).ThenBy(x => x.Info.Name, StringComparer.CurrentCultureIgnoreCase)
            : item.Children.OrderBy(x => x.Info.Name, StringComparer.CurrentCultureIgnoreCase);
        node.Nodes.AddRange((_descending ? ordered.Reverse() : ordered).Select(MakeNode).ToArray());
    }

    private void Sort(bool bySize)
    {
        _descending = _sortBySize == bySize ? !_descending : bySize;
        _sortBySize = bySize;
        if (_tree.Nodes.Count == 0 || _tree.Nodes[0].Tag is not RemovalItem root) return;

        var loaded = new Dictionary<RemovalItem, bool>(ReferenceEqualityComparer.Instance);
        var selection = _tree.SelectedNode?.Tag;
        var top = _tree.TopNode?.Tag;
        TreeNode? selectedNode = null, topNode = null;

        void Capture(TreeNode node)
        {
            // A collapsed parent may still contain expanded descendants. Stop only
            // at leaves or a placeholder that has never been materialized.
            if (node.Tag is not RemovalItem item || node.Nodes.Count == 0 || node.Nodes[0].Tag == null) return;
            loaded.Add(item, node.IsExpanded);
            foreach (TreeNode child in node.Nodes) Capture(child);
        }

        void Restore(TreeNode node)
        {
            if (node.Tag is not RemovalItem item) return;
            if (ReferenceEquals(selection, item)) selectedNode = node;
            if (ReferenceEquals(top, item)) topNode = node;
            if (!loaded.TryGetValue(item, out var expanded)) return;
            if (expanded) node.Expand();
            else LoadChildren(node, item);
            foreach (TreeNode child in node.Nodes) Restore(child);
        }

        Capture(_tree.Nodes[0]);
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            var node = MakeNode(root);
            _tree.Nodes.Add(node);
            Restore(node);
            _tree.SelectedNode = selectedNode;
            if (topNode != null) _tree.TopNode = topNode;
        }
        finally { _tree.EndUpdate(); }
    }

    private void DrawEntry(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node?.Tag is not RemovalItem item)
        {
            e.DrawDefault = true;
            return;
        }
        var area = e.Bounds;
        area.Width = _tree.ClientSize.Width - area.X;
        var selected = e.State.HasFlag(TreeNodeStates.Selected);
        var color = selected ? SystemColors.HighlightText : _tree.ForeColor;
        e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : SystemBrushes.Window, area);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                      TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var size = new Rectangle(area.Right - SizeColumnWidth, area.Top, SizeColumnWidth, area.Height);
        area.Width -= size.Width;
        if (area.Width > 0)
        {
            var caption = item.Selected || item.SelectedCount == 0
                ? item.Info.Name
                : $"[{item.SelectedCount:N0}/{item.Count:N0}]  {item.Info.Name}";
            TextRenderer.DrawText(e.Graphics, caption, _tree.Font, area, color, flags);
        }
        TextRenderer.DrawText(e.Graphics, FormatSize(item.Bytes), _tree.Font,
            size, color, flags | TextFormatFlags.Right);
    }

    private void TreeAfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_changing || e.Node?.Tag is not RemovalItem item) return;
        ChangeSelection(e.Node, item, e.Node.Checked);
    }

    private void SelectAll(bool select)
    {
        if (_tree.Nodes.Count > 0 && _tree.Nodes[0].Tag is RemovalItem root)
            ChangeSelection(_tree.Nodes[0], root, select);
    }

    private void ChangeSelection(TreeNode node, RemovalItem item, bool select)
    {
        item.Select(select);
        _changing = true;
        _tree.BeginUpdate();
        try
        {
            Synchronize(node);
            for (var parent = node.Parent; parent != null; parent = parent.Parent)
                if (parent.Tag is RemovalItem ancestor && parent.Checked != ancestor.Selected)
                    parent.Checked = ancestor.Selected;
        }
        finally
        {
            _tree.EndUpdate();
            _changing = false;
        }
        _tree.Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void Synchronize(TreeNode node)
    {
        if (node.Tag is not RemovalItem item) return;
        if (node.Checked != item.Selected) node.Checked = item.Selected;
        if (node.Nodes.Count == 0) return;
        foreach (TreeNode child in node.Nodes) Synchronize(child);
    }

    internal void OpenLocation()
    {
        if (CurrentPath is not { } path) return;
        try { WindowsTools.OpenExplorerFocusedOnObject(path); }
        catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException or InvalidOperationException)
        {
            LogWriter.WriteExceptionToLog(ex);
        }
    }
}
