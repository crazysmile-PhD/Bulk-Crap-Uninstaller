#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-68")]
public sealed class MergedNoteTests
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("bcu-merged-notes-");
    private string Filename => Path.Combine(_dir.FullName, "CustomNotes.xml");
    private const string Original = "original annotation";

    [TestCleanup]
    public void Cleanup() => _dir.Delete(true);

    private sealed class Source(string id, string folder) : IIndependantUninstallerFactory
    {
        public string DisplayName => id;

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback) =>
            [new() { DisplayName = "Example", InstallLocation = folder, CacheIdOverride = id }];
    }

    private ApplicationUninstallerEntry Scan()
    {
        var options = new ApplicationDiscoveryOptions
        {
            CustomNotes = new CustomNotesManager(Filename), ScanRegistry = false, ScanDrives = false,
            LoadIcons = false, StartupSources = []
        };
        var list = ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options,
            [new Source("target", _dir.FullName), new Source("source", _dir.FullName)], error => throw error);
        Assert.AreEqual("target", list.Single().GetCacheId());
        return list.Single();
    }

    [TestMethod]
    [DataRow("x")]
    [DataRow("")]
    [DataRow("REPLACED ANNOTATION")]
    [DataRow("a much longer annotation than either original")]
    public void DesktopEditSurvivesRepeatedDiscoveryAndOtherWriters(string edit)
    {
        var store = new CustomNotesManager(Filename);
        store.SetNotes(["target"], "old");
        store.SetNotes(["source"], Original);
        var app = Scan();
        Assert.AreEqual(Original, app.CustomNote);
        Assert.IsTrue(DesktopNoteUpdates.TrySave(store, new Dictionary<string, string> { ["target"] = app.CustomNote }, edit, [app], e => throw e));
        new CustomNotesManager(Filename).SetNotes(["unrelated"], "keep");
        var saved = File.ReadAllBytes(Filename);
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(edit, Scan().CustomNote);
            var notes = store.Load();
            Assert.AreEqual(!string.IsNullOrEmpty(edit), notes.ContainsKey("target"));
            Assert.AreEqual(Original, notes["source"]);
            Assert.AreEqual("keep", notes["unrelated"]);
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(Filename));
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("mine")]
    public void ANewSourceCannotReplaceAnEditOrFeedStaleTextIntoAnotherTransfer(string edit)
    {
        var store = new CustomNotesManager(Filename);
        store.SetNotes(["source"], Original);
        var initial = store.BeginTransferSession();
        initial.Record("source", "target");
        initial.Commit();
        store.SetNotes(["target"], edit);
        store.SetNotes(["otherSource"], "a much longer incoming note");

        var next = new CustomNotesManager(Filename).BeginTransferSession();
        next.Record("otherSource", "target");
        next.Record("target", "copy");
        var notes = next.Commit();
        Assert.AreEqual(edit, notes.GetValueOrDefault("target", string.Empty));
        Assert.AreEqual(edit, notes.GetValueOrDefault("copy", string.Empty));
        Assert.AreEqual(Original, notes["source"]);
    }

    [TestMethod]
    public void EditingAndClearingWhileATransferIsPendingCannotReviveItsMissingTarget()
    {
        var store = new CustomNotesManager(Filename);
        store.SetNotes(["source"], Original);
        var pending = store.BeginTransferSession();
        pending.Record("source", "target");
        var writer = new CustomNotesManager(Filename);
        writer.SetNotes(["target"], "draft");
        writer.SetNotes(["target"], null);
        Assert.IsFalse(pending.Commit().ContainsKey("target"));
        Assert.IsFalse(File.ReadAllText(Filename).Contains("draft", StringComparison.Ordinal));
        writer.SetNotes(["target"], "new");
        var next = store.BeginTransferSession();
        next.Record("source", "target");
        Assert.AreEqual("new", next.Commit()["target"]);
    }

    [TestMethod]
    public void FirstDesktopNoteTakesPrecedenceOverALaterImport()
    {
        var store = new CustomNotesManager(Filename);
        var app = Scan();
        Assert.IsTrue(DesktopNoteUpdates.TrySave(store, new Dictionary<string, string> { ["target"] = app.CustomNote }, "mine", [app], e => throw e));
        store.SetNotes(["source"], Original);
        Assert.AreEqual("mine", Scan().CustomNote);
        Assert.AreEqual(Original, store.Load()["source"]);
    }

    [TestMethod]
    [DataRow("x")]
    [DataRow("")]
    public void ExplicitBatchEditsProtectEvenTargetsAlreadyAtTheRequestedValue(string edit)
    {
        var store = new CustomNotesManager(Filename);
        store.SetNotes(["a"], edit);
        store.SetNotes(["b"], "different");
        store.SetNotes(["source"], Original);
        var pending = store.BeginTransferSession();
        pending.Record("source", "a");

        Assert.IsTrue(DesktopNoteUpdates.TrySave(store, new Dictionary<string, string> { ["a"] = edit, ["b"] = "different" }, edit, [], e => throw e));
        Assert.AreEqual(edit, pending.Commit().GetValueOrDefault("a", string.Empty));

        var next = new CustomNotesManager(Filename).BeginTransferSession();
        next.Record("source", "a");
        next.Record("source", "b");
        var saved = next.Commit();
        Assert.AreEqual(edit, saved.GetValueOrDefault("a", string.Empty));
        Assert.AreEqual(edit, saved.GetValueOrDefault("b", string.Empty));
        Assert.AreEqual(Original, saved["source"]);
    }
}
