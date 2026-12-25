#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Bcu.CommandLine;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk.Confidence;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ConsoleCommandTests
{
    [TestMethod]
    [DataRow("--dry-ru")]
    [DataRow("—dry-run")]
    [DataRow("/N-")]
    [DataRow("/Q-")]
    [DataRow("/Q /Q")]
    [DataRow("/N --dry-run")]
    [DataRow("/J=Good /J=Bad")]
    [DataRow("/J /J=Good")]
    [DataRow("/J=Good /J")]
    [DataRow("/J=0")]
    [DataRow("/J=Good,Bad")]
    [DataRow("/J=")]
    [DataRow("/J=Invalid")]
    [DataRow("/U /J")]
    [DataRow("/U /J=VeryGood")]
    [DataRow("--measure-sizes")]
    [DataRow("--format=json")]
    [DataRow("another.bcul")]
    public void InvalidSwitchesCannotFallThroughToARealUninstall(string tail)
    {
        ArgumentNullException.ThrowIfNull(tail);
        Assert.IsNull(Options.Parse(["uninstall", "list.bcul", .. tail.Split(' ')], redirected: false));
    }

    [TestMethod]
    public void CleanupRequiresInteractiveConfirmationUnlessPreviewing()
    {
        Assert.IsNull(Options.Parse(["uninstall", "list.bcul"], redirected: true));
        Assert.IsNull(Options.Parse(["uninstall", "list.bcul", "/J"], redirected: true));
        var unattended = Options.Parse(["uninstall", "list.bcul", "/U"], redirected: true);
        Assert.IsTrue(unattended?.Unattended);
        var review = Options.Parse(["uninstall", "list.bcul", "/J"], redirected: false);
        Assert.IsNotNull(review);
        Assert.IsTrue(review.ReviewLeftovers);
        Assert.IsNull(review.MinimumConfidence);
        var preview = Options.Parse(["Uninstall", "/u", "/V", "--Dry-Run", "/j=good", @"C:\my list.bcul"], redirected: true);
        Assert.IsNotNull(preview);
        Assert.IsTrue(preview.DryRun);
        Assert.IsTrue(preview.Unattended);
        Assert.IsTrue(preview.Verbose);
        Assert.IsTrue(preview.ReviewLeftovers);
        Assert.AreEqual(ConfidenceLevel.Good, preview.MinimumConfidence);
        Assert.AreEqual(@"C:\my list.bcul", preview.File);
    }

    [TestMethod]
    public void FormatAndSizeChoicesOnlyApplyToInventoryCommands()
    {
        Assert.IsNull(Options.Parse(["export", "/F=json"], redirected: false));
        Assert.IsNull(Options.Parse(["list", "file.xml"], redirected: false));
        Assert.IsNull(Options.Parse(["list", "/F=xml", "--format=json"], redirected: false));
        Assert.IsNull(Options.Parse(["list", "/F=zip"], redirected: false));
        Assert.IsNull(Options.Parse(["export", "/n", "file.xml"], redirected: false));
        Assert.AreEqual(Command.Help, Options.Parse(["uninstall", "/?"], redirected: true)?.Action);
        var list = Options.Parse(["list", "/f=JSON"], redirected: true);
        Assert.IsNotNull(list);
        Assert.AreEqual(OutputFormat.Json, list.Format);
        Assert.IsFalse(list.MeasureSizes);
        var export = Options.Parse(["export", "--format=xml", "list.xml", "--measure-sizes"], redirected: true);
        Assert.IsNotNull(export);
        Assert.IsTrue(export.MeasureSizes);
        Assert.AreEqual(OutputFormat.Xml, export.Format);
    }

    [TestMethod]
    public void XmlStreamsWithoutClosingTheCallerOrChangingTheApplication()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "編輯器 & editor", Publisher = "one < two" };
        var xml = ApplicationEntrySerializer.SerializeApplicationEntriesToXml([app]);
        using var output = new MemoryStream();
        ApplicationEntrySerializer.WriteXml(output, [app]);
        Assert.IsTrue(output.CanWrite);
        Assert.AreEqual(xml, Encoding.UTF8.GetString(output.ToArray()));
        Assert.AreEqual("編輯器 & editor", app.DisplayName);
    }

    [TestMethod]
    public void ConsoleSkipsOnlyImageExtraction()
    {
        var desktop = InfoAdderManager.CreateDefaultInfoAdders(true).ToList();
        var cli = InfoAdderManager.CreateDefaultInfoAdders(true, CancellationToken.None, loadIcons: false).ToList();
        Assert.HasCount(3, desktop.Where(IsIcon).ToArray());
        CollectionAssert.AreEqual(desktop.Where(rule => !IsIcon(rule)).Select(rule => rule.GetType()).ToArray(),
            cli.Select(rule => rule.GetType()).ToArray());
        static bool IsIcon(IMissingInfoAdder rule) => rule is BasicIconGetter or KnownNameIconGetter or FileIconGetter;
    }

    [TestMethod]
    public void ConsoleQueueOnlyReturnsWhenEverySimulatedEntryIsFinished()
    {
        var entries = Enumerable.Range(0, 30).Select(_ => new BulkUninstallEntry(new ApplicationUninstallerEntry(),
            false, UninstallStatus.Waiting)).ToList();
        using var queue = UninstallManager.CreateBulkUninstallTask(entries, new BulkUninstallConfiguration(false, true, false));
        var caller = Environment.CurrentManagedThreadId;
        var lastCallback = 0;
        queue.OnStatusChanged += (_, _) => lastCallback = Environment.CurrentManagedThreadId;
        queue.RunToCompletion();
        Assert.AreEqual(caller, lastCallback);
        Assert.IsTrue(queue.Finished);
        Assert.IsTrue(entries.TrueForAll(item => item.Finished));
        Assert.AreEqual(0, Bcu.CommandLine.Program.UninstallResult(entries));
    }
}
