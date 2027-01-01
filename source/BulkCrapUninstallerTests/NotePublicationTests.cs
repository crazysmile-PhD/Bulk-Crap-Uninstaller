#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Properties;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P1Regression")]
public sealed class NotePublicationTests
{
    private sealed class Source(string id, string folder) : IIndependantUninstallerFactory
    {
        public string DisplayName => id;

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback) =>
            [new() { DisplayName = "Example", InstallLocation = folder, CacheIdOverride = id }];
    }

    [TestMethod]
    public void CancellationInTheFinalProgressCallbackDoesNotCommitMergedNotes()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-scan-");
        try
        {
            var path = Path.Combine(folder.FullName, "notes.xml");
            var store = new CustomNotesManager(path);
            store.SetNotes(["target"], "Mine");
            store.SetNotes(["source"], "Example");
            var original = File.ReadAllBytes(path);
            var options = new ApplicationDiscoveryOptions
            {
                CustomNotes = store, ScanRegistry = false, ScanDrives = false, LoadIcons = false, StartupSources = []
            };
            IIndependantUninstallerFactory[] sources = [new Source("target", folder.FullName), new Source("source", folder.FullName)];
            using var stop = new CancellationTokenSource();
            void Report(ListGenerationProgress p)
            {
                if (p.Message == Localisation.Progress_Startup && p.Inner is { CurrentCount: 1, TotalCount: 1 })
                    stop.Cancel();
            }

            Assert.Throws<OperationCanceledException>(() =>
                ApplicationUninstallerFactory.GetUninstallerEntries(Report, options, sources, _ => { }, stop.Token));
            Assert.IsTrue(stop.IsCancellationRequested);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));

            var completed = ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options, sources, _ => { });
            Assert.AreEqual("Example", completed.Single().CustomNote);
            Assert.AreEqual("Example", store.Load()["target"]);
        }
        finally
        {
            foreach (var file in folder.GetFiles()) file.Delete();
            folder.Delete();
        }
    }

    [TestMethod]
    public void DiscardingAnInventoryAfterIconLoadingDiscardsAllPendingTransfers()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-publish-");
        try
        {
            var path = Path.Combine(folder.FullName, "notes.xml");
            var store = new CustomNotesManager(path);
            store.SetNotes(["source"], "Example");
            store.SetNotes(["target"], "Mine");
            var original = File.ReadAllBytes(path);
            var options = new ApplicationDiscoveryOptions
            {
                CustomNotes = store, ScanRegistry = false, ScanDrives = false, LoadIcons = false, StartupSources = []
            };
            var entries = ApplicationUninstallerFactory.DiscoverEntries(_ => { }, options,
                [new Source("target", folder.FullName), new Source("source", folder.FullName)],
                _ => { }, CancellationToken.None, out var transfers);
            var ready = new InventorySnapshot(entries, true);
            var pending = new UninstallerListViewUpdater.PendingInventory(ready, transfers);
            var errors = new List<Exception>();
            Assert.AreSame(InventorySnapshot.Empty, pending.Publish(new OperationCanceledException(), false, errors.Add));
            Assert.AreSame(InventorySnapshot.Empty, pending.Publish(new IOException(), false, errors.Add));
            Assert.AreSame(InventorySnapshot.Empty, pending.Publish(null, true, errors.Add));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            Assert.AreSame(ready, pending.Publish(null, false, errors.Add));
            Assert.AreEqual("Example", ready.Entries.Single().CustomNote);
            Assert.AreEqual("Example", store.Load()["target"]);
            Assert.IsEmpty(errors);
        }
        finally
        {
            foreach (var file in folder.GetFiles()) file.Delete();
            folder.Delete();
        }
    }

    [TestMethod]
    public void ATransferCanBeCancelledWhileAnotherWriterHoldsTheLock()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-lock-");
        try
        {
            var path = Path.Combine(folder.FullName, "notes.xml");
            var store = new CustomNotesManager(path);
            store.SetNotes(["source"], "Example");
            var pending = store.BeginTransferSession();
            pending.Record("source", "target");
            using var held = File.Open(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var stop = new CancellationTokenSource();
            stop.CancelAfter(TimeSpan.FromMilliseconds(50));
            Assert.Throws<OperationCanceledException>(() => pending.Commit(stop.Token));
            Assert.IsFalse(store.Load().ContainsKey("target"));
        }
        finally
        {
            foreach (var file in folder.GetFiles()) file.Delete();
            folder.Delete();
        }
    }
}
