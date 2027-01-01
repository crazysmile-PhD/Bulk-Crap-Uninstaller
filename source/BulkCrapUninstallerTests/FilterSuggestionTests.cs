using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Controls.Filtering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-98")]
public sealed class FilterSuggestionTests
{
    private static readonly string[] BooleanSuggestions = ["True", "False"];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SuggestionsFollowTheCurrentFieldWithoutChangingEitherRule(bool detach)
    {
        using var editor = new FilterEditor();
        var input = (TextBox)editor.Controls.Find("textBoxFilterText", true).Single();
        var before = new FilterCondition("True", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected));
        var after = new FilterCondition("Text", ComparisonMethod.Any, null);
        var edits = 0;
        editor.ComparisonMethodChanged += (_, _) => edits++;
        for (var i = 0; i < 3; i++)
        {
            editor.TargetFilterCondition = before;
            CollectionAssert.AreEquivalent(BooleanSuggestions, input.AutoCompleteCustomSource.Cast<string>().ToArray());
            if (detach)
            {
                editor.TargetFilterCondition = null;
                Assert.AreEqual(0, input.AutoCompleteCustomSource.Count);
            }
            editor.TargetFilterCondition = after;
            Assert.AreEqual(0, input.AutoCompleteCustomSource.Count);
            Assert.AreEqual("Text", input.Text);
        }
        Assert.AreEqual(0, edits);
        Assert.AreEqual(nameof(ApplicationUninstallerEntry.IsProtected), before.TargetPropertyId);
        Assert.AreEqual(string.Empty, after.TargetPropertyId);
    }

    [TestMethod]
    public void ClearingTheRuleSelectionAlsoClearsTheEmbeddedEditor()
    {
        using var editor = new UninstallListEditor();
        var list = (ListBox)editor.Controls.Find("listBoxConditions", true).Single();
        var input = (TextBox)editor.Controls.Find("textBoxFilterText", true).Single();
        _ = list.Handle;
        list.Items.Add(new FilterCondition("True", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected)));
        list.SelectedIndex = 0;
        Assert.AreEqual(2, input.AutoCompleteCustomSource.Count);
        list.SelectedIndex = -1;
        Assert.AreEqual(0, input.AutoCompleteCustomSource.Count);
        list.Items.Add(new FilterCondition("Example", ComparisonMethod.Any, null));
        list.SelectedIndex = 1;
        Assert.AreEqual("Example", input.Text);
        Assert.AreEqual(0, input.AutoCompleteCustomSource.Count);
    }
}
