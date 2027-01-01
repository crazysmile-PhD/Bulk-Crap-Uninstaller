#nullable enable
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-16")]
public sealed class TreeMapActivationTests
{
    private sealed record App(int Size);

    private static void Press(ModelTreeMap<App> map, Keys key)
    {
        var args = new KeyEventArgs(key);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(map, [args]);
        Assert.IsTrue(args.Handled);
    }

    [TestMethod]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Space)]
    [DataRow(Keys.Apps)]
    [DataRow(Keys.Shift | Keys.F10)]
    public void ResizingAndSortingPreserveTheHighlightedObject(Keys key)
    {
        using var map = new ModelTreeMap<App> { Width = 650, Height = 280, SizeFor = x => x.Size };
        var a = new App(5);
        var b = new App(5);
        App? selected = null, highlighted = null;
        map.Highlighted += app => highlighted = app;
        map.Activated += (app, _, menu) =>
        {
            Assert.AreSame(highlighted, app);
            Assert.AreEqual(key is Keys.Apps or (Keys.Shift | Keys.F10), menu.HasValue);
            selected = app;
        };
        map.Populate([a, b]);
        Press(map, Keys.End);
        Assert.AreSame(b, highlighted);
        map.Width += 60;
        Press(map, key);
        Assert.AreSame(b, selected);
        selected = null;
        map.Populate([b, new App(15), a]);
        Press(map, key);
        Assert.AreSame(b, selected);
    }

    [TestMethod]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Space)]
    [DataRow(Keys.Apps)]
    public void LosingTheHighlightedRowRequiresAnotherKeyPress(Keys key)
    {
        using var map = new ModelTreeMap<App> { Width = 650, Height = 280, SizeFor = x => x.Size };
        var a = new App(1);
        var b = new App(1);
        App? selected = null, highlighted = null;
        map.Highlighted += app => highlighted = app;
        map.HighlightCleared += () => highlighted = null;
        map.Activated += (app, _, _) => selected = app;
        map.Populate([a, b]);
        Press(map, Keys.End);
        Assert.AreSame(b, highlighted);
        map.Populate([a]);
        Assert.IsNull(highlighted);
        Press(map, key);
        Assert.IsNull(selected);
        Assert.AreSame(a, highlighted);
        Press(map, key);
        Assert.AreSame(a, selected);
    }
}
