#nullable enable
using System;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-65")]
public sealed class TreeMapEmptyTests
{
    private sealed class Row
    {
        internal int Size { get; set; }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void MissingSizesAreExplainedAndTheMapCanRecoverWhenAnEstimateArrives(int unknown)
    {
        const string explanation = "No size estimates yet";
        using var map = new ModelTreeMap<Row>
        {
            SizeFor = row => row.Size, Width = 540, Height = 160, EmptyMessage = explanation
        };
        var known = new Row { Size = 42 };
        var pending = new Row { Size = unknown };
        Row? highlighted = null;
        Row? activated = null;
        map.Highlighted += row => highlighted = row;
        map.HighlightCleared += () => highlighted = null;
        map.Activated += (row, _, _) => activated = row;
        void Press(Keys key) => typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(map, [new KeyEventArgs(key)]);

        map.Populate([known, pending]);
        Assert.IsTrue(map.TabStop);
        Press(Keys.Home);
        Assert.AreSame(known, highlighted);
        map.Populate([new Row(), pending]);
        Assert.IsNull(highlighted);
        Assert.AreEqual(explanation, map.AccessibleDescription);
        Assert.IsFalse(map.TabStop);
        Press(Keys.Enter);
        Assert.IsNull(activated);
        pending.Size = 100;
        map.Populate([pending]);
        Assert.IsTrue(map.TabStop);
        Assert.IsTrue(string.IsNullOrEmpty(map.AccessibleDescription));
        Press(Keys.Enter);
        Assert.AreSame(pending, highlighted);
        Assert.IsNull(activated);
        Press(Keys.Enter);
        Assert.AreSame(pending, activated);
    }
}
