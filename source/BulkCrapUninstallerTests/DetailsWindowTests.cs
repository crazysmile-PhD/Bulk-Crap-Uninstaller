using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class DetailsWindowTests
{
    [TestMethod]
    public void AboutShowsCurrentRuntimeAndCreditsWithAnAccessibleCloseAction()
    {
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            using var window = new AboutBox();
            window.Show();
            var layout = window.Controls.OfType<TableLayoutPanel>().Single();
            var labels = layout.Controls.OfType<Label>().Select(x => x.Text).ToList();
            Assert.IsTrue(labels.Exists(text => text.Contains(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                StringComparison.Ordinal)));
            var credits = layout.Controls.OfType<ListBox>().Single();
            Assert.IsTrue(credits.Items.Count >= 23);
            Assert.IsFalse(string.IsNullOrEmpty(credits.AccessibleName));
            var actions = layout.Controls.OfType<FlowLayoutPanel>().Single();
            var close = actions.Controls.OfType<Button>().Single(x => x.DialogResult == DialogResult.Cancel);
            Assert.AreSame(close, window.AcceptButton);
            Assert.AreSame(close, window.CancelButton);
            Assert.IsTrue(actions.Controls.OfType<Button>().All(x => x.Visible && actions.ClientRectangle.Contains(x.Bounds)));
            WindowImage.Capture(window, "About-zh-Hant.png");
            window.Size = window.MinimumSize;
            window.PerformLayout();
            Assert.IsTrue(credits.Height >= credits.ItemHeight);
            Assert.IsTrue(actions.Controls.OfType<Button>().All(x => actions.ClientRectangle.Contains(x.Bounds)));
        }
        finally { CultureInfo.CurrentUICulture = ui; }
    }

    [TestMethod]
    public void DetailsUseOnePickerAndOnlyPublishTheLatestPage()
    {
        var ui = CultureInfo.CurrentUICulture;
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("zh-TW");
            using var window = new PropertiesWindow();
            Assert.IsTrue(window.SetApplications([App("Audio Studio"), App("Image Editor")]));
            window.Show();
            var picker = window.Controls.OfType<ComboBox>().Single();
            var grid = window.Controls.OfType<DataGridView>().Single();
            var buttons = window.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<RadioButton>().ToArray();
            Assert.HasCount(4, buttons);
            Assert.AreEqual(2, picker.Items.Count);
            Assert.IsTrue(picker.Visible);
            Assert.IsEmpty(window.Controls.OfType<TabControl>());
            foreach (var button in buttons) Assert.IsTrue(button.Height >= window.LogicalToDeviceUnits(40));
            buttons[2].PerformClick();
            buttons[1].PerformClick();
            picker.SelectedIndex = 1;
            buttons[0].PerformClick();
            WaitForPage(grid);
            Assert.AreEqual("Image Editor", grid.Rows[0].Cells[1].Value);
            Assert.AreEqual("Example Software", grid.Rows[1].Cells[1].Value);
            Assert.IsTrue(grid.Rows[0].Height >= window.LogicalToDeviceUnits(34));
            Assert.Contains("Image Editor", window.Text);
            Assert.IsTrue(grid.ReadOnly);
            WindowImage.Capture(window, "Details-zh-Hant.png");
            buttons[3].PerformClick();
            window.Close();
            Application.DoEvents();
        }
        finally
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static void WaitForPage(DataGridView grid)
    {
        var start = Stopwatch.StartNew();
        while (grid.RowCount == 0 && start.Elapsed < TimeSpan.FromSeconds(10))
        {
            Application.DoEvents();
            Thread.Yield();
        }
        Assert.IsGreaterThan(1, grid.RowCount);
    }

    private static ApplicationUninstallerEntry App(string name) => new()
    {
        DisplayName = name, Publisher = "Example Software", DisplayVersion = "2.7.0",
        InstallLocation = @"C:\Program Files\" + name, InstallDate = new DateTime(2026, 11, 12),
        EstimatedSize = FileSize.FromKilobytes(1572864), IsValid = true, IsRegistered = false,
        Is64Bit = Klocman.Tools.MachineType.X64, UninstallerKind = UninstallerType.InnoSetup
    };
}
