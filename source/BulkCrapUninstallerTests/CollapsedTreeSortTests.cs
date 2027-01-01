using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalUninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-96")]
public sealed class CollapsedTreeSortTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RepeatedSortPreservesHiddenExpansionAndUncheckedLeaves(bool bySize)
    {
        var directory = Directory.CreateTempSubdirectory("bcu-collapsed-");
        try
        {
            var inner = directory.CreateSubdirectory(Path.Combine("outer", "inner"));
            var unopened = directory.CreateSubdirectory(Path.Combine("outer", "unopened"));
            File.WriteAllText(Path.Combine(inner.FullName, "a-small"), "1");
            File.WriteAllText(Path.Combine(inner.FullName, "z-large"), "12345");
            File.WriteAllText(Path.Combine(unopened.FullName, "item"), "2");
            var plan = FolderRemoval.Review(directory.FullName);
            using var view = new TargetList();
            var tree = view.Controls.OfType<TreeView>().Single();
            _ = tree.Handle;
            view.Populate(plan.Root);
            TreeNode Outer() => tree.Nodes[0].Nodes[0];
            TreeNode Child(string name) => Outer().Nodes.Cast<TreeNode>().Single(node => node.Text == name);
            TreeNode Small() => Child("inner").Nodes.Cast<TreeNode>().Single(node => node.Text == "a-small");
            Outer().Expand();
            Child("inner").Expand();
            Small().Checked = false;
            tree.SelectedNode = Outer();
            var focus = Outer().Tag;
            var count = plan.Root.SelectedCount;
            var bytes = plan.Root.SelectedBytes;

            // A keyboard collapse retains descendant expansion, unlike recursive Collapse().
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var left = Message.Create(tree.Handle, 0x100, (IntPtr)Keys.Left, IntPtr.Zero);
            typeof(TreeView).GetMethod("WndProc", flags)!.Invoke(tree, [left]);
            Assert.IsFalse(Outer().IsExpanded);
            Assert.IsTrue(Child("inner").IsExpanded);
            var sort = typeof(TargetList).GetMethod("Sort", flags)!;
            foreach (var size in new[] { bySize, !bySize, bySize })
            {
                sort.Invoke(view, [size]);
                Assert.IsFalse(Outer().IsExpanded);
                Assert.AreSame(focus, tree.SelectedNode!.Tag);
                Assert.AreEqual(count, plan.Root.SelectedCount);
                Assert.AreEqual(bytes, plan.Root.SelectedBytes);
            }
            Outer().Expand();
            Assert.IsTrue(Child("inner").IsExpanded);
            Assert.IsFalse(Small().Checked);
            Assert.AreEqual(bySize ? "z-large" : "a-small", Child("inner").Nodes[0].Text);
            Assert.IsNull(Child("unopened").Nodes[0].Tag);
        }
        finally { directory.Delete(true); }
    }
}
