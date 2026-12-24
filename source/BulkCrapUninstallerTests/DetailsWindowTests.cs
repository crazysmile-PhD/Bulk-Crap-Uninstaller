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
