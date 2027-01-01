using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools.Startup;
using UninstallTools.Startup.Service;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class StartupWindowTests
{
    private static ServiceEntry App(string name, StartMode mode = StartMode.Automatic, ServiceHost type = ServiceHost.Own) =>
        new(new ServiceRegistration(name, name, type, $@"C:\Apps\{name}\service.exe", mode, "Fixture"));

    [TestMethod]
    public void ReloadDoesNotBlockTheWindowAndSwitchingSourcesCannotRetainHiddenSelections()
    {
        var culture = CultureInfo.CurrentUICulture;
        using var release = new ManualResetEventSlim();
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            var entries = new StartupEntryBase[] { App("Audio Studio"), App("Photo Editor", StartMode.Disabled),
                App("Video Export", StartMode.Manual), App("Media Sync") };
            var uiThread = Environment.CurrentManagedThreadId;
            var loaderThread = uiThread;
            var source = new StartupDiscoverySource("Fixture", _ =>
            {
                loaderThread = Environment.CurrentManagedThreadId;
                if (!release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
                return entries;
            });
            using var window = new StartupManagerWindow([source]);
            window.Show();
            var list = window.Controls.OfType<ModelListView<StartupEntryBase>>().Single();
            var toolbar = window.Controls.OfType<TableLayoutPanel>().Single();
            var picker = toolbar.Controls.OfType<ComboBox>().Single();
            var buttons = toolbar.Controls.OfType<Button>().ToArray();
            var enable = buttons.Single(button => button.Text == "啟用");
            var disable = buttons.Single(button => button.Text == "停用");
            var open = buttons.Single(button => button.Text == "開啟可執行程式位置");
            Assert.AreEqual(4, picker.Items.Count);
            Assert.AreEqual("開機啟動項目管理員", window.Text);
            Assert.IsNull(window.AcceptButton);
            Assert.IsNotNull(window.CancelButton);
            Assert.IsFalse(open.Enabled);
            Assert.IsTrue(open.Height >= window.LogicalToDeviceUnits(40));
            Assert.IsTrue(buttons.All(button => button.Height >= window.LogicalToDeviceUnits(40)));
            release.Set();
            var elapsed = Stopwatch.StartNew();
            while (list.Items.Count == 0 && elapsed.Elapsed < TimeSpan.FromSeconds(12))
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Assert.AreNotEqual(uiThread, loaderThread);
            Assert.AreEqual(entries.Length, list.Items.Count);
            list.SelectObjects([entries[0]]);
            Application.DoEvents();
            Assert.IsTrue(open.Enabled);
            Assert.IsFalse(enable.Enabled);
            Assert.IsTrue(disable.Enabled);
            WindowImage.Capture(window, "Startup-zh-Hant.png");
            list.SelectObjects(entries);
            Application.DoEvents();
            Assert.IsTrue(enable.Enabled);
            Assert.IsTrue(disable.Enabled);
            picker.SelectedIndex = 2;
            Assert.AreEqual(0, list.Items.Count);
            Assert.IsFalse(open.Enabled);
            Assert.IsFalse(enable.Enabled);
            Assert.IsFalse(disable.Enabled);
            picker.SelectedIndex = 3;
            Assert.AreEqual(entries.Length, list.Items.Count);
            Assert.IsFalse(open.Enabled);
            window.Close();
            Application.DoEvents();
        }
        finally
        {
            release.Set();
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [TestMethod]
    public void SimulatedOrSharedSelectionsCannotChangeStartupState()
    {
        var app = App("Demo");
        Assert.IsTrue(StartupManagerWindow.CanEdit([app], false));
        Assert.IsFalse(StartupManagerWindow.CanEdit([app], true));
        Assert.IsFalse(StartupManagerWindow.CanEdit([app, App("Shared", type: ServiceHost.Shared)], false));
        Assert.IsFalse(StartupManagerWindow.CanEdit([], false));
    }

    [TestMethod]
    public void CancellationStopsBeforeOpeningAStartupProvider()
    {
        var source = new StartupDiscoverySource("Fixture", _ => throw new InvalidOperationException());
        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            using var snapshot = StartupListData.Read([source], new CancellationToken(true));
        });
    }

    [TestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-39")]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedReloadClearsStaleSelectionsAndRetriesEverySource(bool throws)
    {
        var original = App("Original");
        var current = App("Current");
        var round = 0;
        var reads = 0;
        var sources = new[]
        {
            new StartupDiscoverySource("first", _ => [round == 0 ? original : current]),
            new StartupDiscoverySource("second", report =>
            {
                if (round == 1)
                {
                    var failure = new System.IO.IOException("fixture");
                    if (throws) throw failure;
                    report(failure);
                }
                return [];
            }),
            new StartupDiscoverySource("third", _ => { reads++; return []; })
        };
        string? error = null;
        using var window = new StartupManagerWindow(sources, message => error = message);
        window.Show();
        var list = window.Controls.OfType<ModelListView<StartupEntryBase>>().Single();
        Pump(() => window.CurrentItems != null);
        Assert.AreSame(original, window.CurrentItems!.Single());
        list.SelectObjects([original]);
        Assert.IsNotEmpty(list.SelectedObjects);
        round++;
        var failed = window.ReloadAsync();
        Assert.IsNull(window.CurrentItems);
        Pump(() => failed.IsCompleted);
        Assert.IsTrue(failed.IsCompletedSuccessfully);
        Assert.IsNull(window.CurrentItems);
        Assert.IsFalse(list.Enabled);
        Assert.IsEmpty(list.Objects);
        Assert.IsEmpty(list.SelectedObjects);
        Assert.IsNotNull(error);
        StringAssert.Contains(error, "second", StringComparison.Ordinal);
        Assert.AreEqual(2, reads);
        round++;
        var recovered = window.ReloadAsync();
        Pump(() => recovered.IsCompleted);
        Assert.IsTrue(recovered.IsCompletedSuccessfully);
        Assert.AreSame(current, window.CurrentItems!.Single());
        Assert.IsTrue(list.Enabled);
        Assert.IsEmpty(list.SelectedObjects);
        Assert.AreEqual(3, reads);

        static void Pump(Func<bool> done)
        {
            var deadline = Stopwatch.StartNew();
            while (!done() && deadline.Elapsed < TimeSpan.FromSeconds(10)) Application.DoEvents();
            Assert.IsTrue(done());
        }
    }
}
