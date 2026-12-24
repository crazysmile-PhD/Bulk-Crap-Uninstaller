using System.Drawing;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class TreeMapLayoutTests
{
    private sealed record App(long Size);

    [TestMethod]
    public void ClicksTargetOnlyPaintedPixelsOfTheIntendedItem()
    {
        var first = new App(10);
        var second = new App(10);
        var layout = new TreeMapLayout<App>();
        layout.Load([first, second], static app => app.Size);
        layout.Arrange(new Rectangle(10, 20, 100, 50));
        Assert.AreSame(first, layout.Tiles[layout.HitTest(new Point(58, 32))].Model);
        Assert.AreEqual(-1, layout.HitTest(new Point(59, 32)), "A gutter is not part of either tile.");
        Assert.AreSame(second, layout.Tiles[layout.HitTest(new Point(60, 32))].Model);
        Assert.AreEqual(-1, layout.HitTest(new Point(110, 32)));
        Assert.AreEqual(-1, layout.HitTest(new Point(32, 69)));
        layout.Arrange(Rectangle.Empty);
        Assert.IsTrue(layout.Tiles.IsEmpty);
        Assert.AreEqual(-1, layout.HitTest(new Point(58, 32)));
    }

    [TestMethod]
    public void ResizingNeverReadsModelsAgainAndEmptyInputsClearSelectionTargets()
    {
        var layout = new TreeMapLayout<App>();
        var reads = 0;
        var input = Enumerable.Range(-1, 11).Select(n => new App(n)).ToArray();
        layout.Load(input, app => { reads++; return app.Size; });
        foreach (var rect in new[] { new Rectangle(0, 0, 160, 300), new Rectangle(0, 0, 761, 287) })
        {
            layout.Arrange(rect);
            Assert.AreEqual(9, layout.Tiles.Length);
            for (var i = 0; i < layout.Tiles.Length; i++)
            {
                var tile = layout.Tiles[i];
                Assert.IsTrue(rect.Contains(tile.Bounds));
                Assert.AreSame(input[^(i + 1)], tile.Model);
                Assert.AreEqual(i, layout.HitTest(tile.Bounds.Location));
                for (var j = 0; j < i; j++) Assert.IsFalse(layout.Tiles[j].Bounds.IntersectsWith(tile.Bounds));
            }
        }
        Assert.AreEqual(input.Length, reads);
        layout.Load([], static app => app.Size);
        layout.Arrange(new Rectangle(0, 0, 300, 150));
        Assert.IsTrue(layout.Tiles.IsEmpty);
    }

    [TestMethod]
    public void OneLargeProductAndManySmallOnesCannotOverflowOrCreateInvisibleTargets()
    {
        var layout = new TreeMapLayout<App>();
        var largest = new App(long.MaxValue);
        layout.Load(Enumerable.Range(0, 10000).Select(_ => new App(1)).Append(largest), static app => app.Size);
        layout.Arrange(new Rectangle(0, 0, 600, 100));
        Assert.AreEqual(1, layout.Tiles.Length);
        Assert.AreSame(largest, layout.Tiles[0].Model);
        layout.Clear();
        Assert.IsTrue(layout.Tiles.IsEmpty);
    }
}
