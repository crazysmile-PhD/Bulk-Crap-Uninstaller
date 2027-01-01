#nullable enable
using System;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-53")]
public sealed class ReviewSummaryTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OptionsAndReviewImmediatelyReflectTheCurrentLimit(bool startEnabled)
    {
        var settings = new Settings { UninstallConcurrency = startEnabled, UninstallConcurrentMaxCount = 3 };
        using var wizard = new BeginUninstallTaskWizard(null, _ => Assert.Fail(), settings) { Opacity = 0 };
        wizard.Initialize([], [], false);
        wizard.Show();
        var tabs = wizard.Controls.OfType<TabControl>().Single();
        var details = (Label)wizard.Controls.Find("summaryDetails", true).Single();
        tabs.SelectedIndex = 2;
        var toggle = (CheckBox)wizard.Controls.Find("checkBoxConcurrent", true).Single();
        var count = toggle.Parent!
            .Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<NumericUpDown>().Single();
        StringAssert.EndsWith(details.Text, startEnabled ? " 3" : " 1", StringComparison.Ordinal);
        toggle.Checked = true;
        StringAssert.EndsWith(details.Text, " 3", StringComparison.Ordinal);
        count.Value = 5;
        Assert.AreEqual(5, settings.UninstallConcurrentMaxCount);
        StringAssert.EndsWith(details.Text, " 5", StringComparison.Ordinal);
        toggle.Checked = false;
        StringAssert.EndsWith(details.Text, " 1", StringComparison.Ordinal);
        settings.UninstallConcurrentMaxCount = 7;
        StringAssert.EndsWith(details.Text, " 1", StringComparison.Ordinal);
        toggle.Checked = true;
        StringAssert.EndsWith(details.Text, " 7", StringComparison.Ordinal);
        tabs.SelectedIndex = 0;
        StringAssert.EndsWith(details.Text, " 7", StringComparison.Ordinal);
        wizard.Close();
        var closed = details.Text;
        settings.UninstallConcurrentMaxCount = 6;
        Assert.AreEqual(closed, details.Text);
    }
}
