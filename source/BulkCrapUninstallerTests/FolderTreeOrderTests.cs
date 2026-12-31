#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalUninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-60")]
public sealed class FolderTreeOrderTests
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-sort-");

    [TestCleanup]
    public void Cleanup() => _folder.Delete(true);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SortingDoesNotResetTheReviewLocationOrChecks(bool collapsed)
    {
        var nested = _folder.CreateSubdirectory(Path.Combine("parent", "nested"));
        var lazy = _folder.CreateSubdirectory("untouched");
        File.WriteAllText(Path.Combine(lazy.FullName, "example.txt"), "sample");
        for (var i = 0; i < 40; i++)
            File.WriteAllBytes(Path.Combine(nested.FullName, i.ToString("D2", CultureInfo.InvariantCulture)), new byte[i]);
        var root = FolderRemoval.Review(_folder.FullName).Root;
        using var host = new Form { Width = 850, Height = 340, ShowInTaskbar = false, Opacity = 0 };
        using var review = new TargetList { Dock = DockStyle.Fill };
        host.Controls.Add(review);
        host.Show();
        review.Populate(root);
        var tree = review.Controls.OfType<TreeView>().Single();
        var header = review.Controls.OfType<Panel>().Single(p => p is not FlowLayoutPanel);
        var bySize = header.Controls.OfType<Button>().Single(b => b.Dock == DockStyle.Right);
        var byName = header.Controls.OfType<Button>().Single(b => b.Dock == DockStyle.Fill);
        TreeNode Child(TreeNode parent, string name) => parent.Nodes.Cast<TreeNode>().Single(n => n.Text == name);
        TreeNode Parent() => Child(tree.Nodes[0], "parent");
        TreeNode Nested() => Child(Parent(), "nested");
        Parent().Expand();
        Nested().Expand();
        var file = Child(Nested(), "20");
        file.Checked = false;
        tree.SelectedNode = file;
        tree.TopNode = Child(Nested(), "18");
        if (collapsed) tree.Nodes[0].Collapse();
        var focus = tree.SelectedNode!.Tag;
        var top = tree.TopNode!.Tag;
        var selectedCount = root.SelectedCount;
        var selectedBytes = root.SelectedBytes;
        void Verify(bool descending)
        {
            Assert.AreEqual(!collapsed, tree.Nodes[0].IsExpanded);
            Assert.AreSame(focus, tree.SelectedNode?.Tag);
            Assert.AreSame(top, tree.TopNode?.Tag);
            Assert.AreEqual(selectedCount, root.SelectedCount);
            Assert.AreEqual(selectedBytes, root.SelectedBytes);
            if (collapsed) return;
            Assert.IsTrue(Parent().IsExpanded && Nested().IsExpanded);
            Assert.IsFalse(Child(Nested(), "20").Checked);
            Assert.AreEqual(descending ? "39" : "00", Nested().Nodes[0].Text);
            Assert.IsNull(Child(tree.Nodes[0], "untouched").Nodes[0].Tag);
            Assert.AreEqual(Path.Combine(nested.FullName, "20"), review.CurrentPath);
        }
        bySize.PerformClick();
        Verify(true);
        bySize.PerformClick();
        Verify(false);
        byName.PerformClick();
        Verify(false);
        byName.PerformClick();
        Verify(true);
    }
}
