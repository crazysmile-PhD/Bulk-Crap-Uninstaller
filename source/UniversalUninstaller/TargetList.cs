using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Klocman;
using Klocman.IO;
using Klocman.Tools;
using UniversalUninstaller.Properties;

namespace UniversalUninstaller;

internal sealed partial class TargetList : UserControl
{
    private int SizeColumnWidth => LogicalToDeviceUnits(96);
    private bool _changing;
    private bool _sortBySize;
    private bool _descending;

    public TargetList()
    {
        InitializeComponent();
        var resources = new ComponentResourceManager(typeof(TargetList));
        var header = new Panel { Dock = DockStyle.Top, Height = Font.Height + LogicalToDeviceUnits(10) };
        var name = new Button { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        var size = new Button { Dock = DockStyle.Right, Width = SizeColumnWidth };
        resources.ApplyResources(name, "olvColumnName", CultureInfo.CurrentUICulture);
        resources.ApplyResources(size, "olvColumnSize", CultureInfo.CurrentUICulture);
        name.Click += (_, _) => Sort(false);
        size.Click += (_, _) => Sort(true);
        header.Controls.Add(name);
        header.Controls.Add(size);
        Controls.Add(header);
        Controls.SetChildIndex(header, 1);

        var images = new ImageList(components ??= new Container()) { ColorDepth = ColorDepth.Depth32Bit };
        images.Images.Add(Resources.Folder_48x48);
        images.Images.Add(Resources.Generic_Document);
        images.Images.Add(Resources.Generic_Application);
        treeListView1.ImageList = images;
        treeListView1.DrawMode = TreeViewDrawMode.OwnerDrawText;
        treeListView1.DrawNode += DrawEntry;
        treeListView1.Resize += (_, _) => treeListView1.Invalidate();
    }

    internal void Populate(RemovalItem root)
    {
        treeListView1.BeginUpdate();
        try
        {
            treeListView1.Nodes.Clear();
            var node = MakeNode(root);
            treeListView1.Nodes.Add(node);
            node.Expand();
            treeListView1.SelectedNode = node;
        }
        finally { treeListView1.EndUpdate(); }
    }

    private static TreeNode MakeNode(RemovalItem item)
    {
        var image = item.Info is DirectoryInfo ? 0 : WindowsTools.IsExectuable(item.Info.Name, false) ? 2 : 1;
        var size = FileSize.FromBytes(item.Bytes).ToString();
        var node = new TreeNode(item.Info.Name, image, image)
        {
            Tag = item, Checked = item.Selected, ToolTipText = $"{item.Info.FullName}  {size}"
        };
        if (item.Children.Count > 0) node.Nodes.Add(new TreeNode());
        return node;
    }

    private void TreeBeforeExpand(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node is not { Tag: RemovalItem item } node || node.Nodes.Count != 1 || node.Nodes[0].Tag != null) return;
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
        if (treeListView1.Nodes.Count != 0 && treeListView1.Nodes[0].Tag is RemovalItem root)
            Populate(root);
    }

    private void DrawEntry(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node?.Tag is not RemovalItem item)
        {
            e.DrawDefault = true;
            return;
        }
        var area = e.Bounds;
        area.Width = treeListView1.ClientSize.Width - area.X;
        var selected = e.State.HasFlag(TreeNodeStates.Selected);
        var color = selected ? SystemColors.HighlightText : treeListView1.ForeColor;
        e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : SystemBrushes.Window, area);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                      TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var size = new Rectangle(area.Right - SizeColumnWidth, area.Top, SizeColumnWidth, area.Height);
        area.Width -= size.Width;
        if (area.Width > 0)
            TextRenderer.DrawText(e.Graphics, item.Info.Name, treeListView1.Font, area, color, flags);
        TextRenderer.DrawText(e.Graphics, FileSize.FromBytes(item.Bytes).ToString(), treeListView1.Font,
            size, color, flags | TextFormatFlags.Right);
    }

    private void TreeAfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_changing || e.Node?.Tag is not RemovalItem item) return;
        item.Select(e.Node.Checked);
        SynchronizeChecks();
    }

    private void SynchronizeChecks()
    {
        _changing = true;
        treeListView1.BeginUpdate();
        try
        {
            UpdateNodes(treeListView1.Nodes);
        }
        finally
        {
            treeListView1.EndUpdate();
            _changing = false;
        }

        static void UpdateNodes(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.Tag is not RemovalItem item) continue;
                if (node.Checked != item.Selected) node.Checked = item.Selected;
                if (node.Nodes.Count != 0) UpdateNodes(node.Nodes);
            }
        }
    }

    private void toolStripButtonSelAll_Click(object? sender, EventArgs e)
    {
        if (treeListView1.Nodes.Count == 0 || treeListView1.Nodes[0].Tag is not RemovalItem root) return;
        root.Select(true);
        SynchronizeChecks();
    }

    private void expand_Click(object? sender, EventArgs e) => treeListView1.ExpandAll();
    private void collapse_Click(object? sender, EventArgs e) => treeListView1.CollapseAll();

    private static void OpenLocation(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Node?.Tag is not RemovalItem item || item.Info is DirectoryInfo) return;
        try { WindowsTools.OpenExplorerFocusedOnObject(item.Info.FullName); }
        catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException or InvalidOperationException)
        {
            LogWriter.WriteExceptionToLog(ex);
        }
    }
}
