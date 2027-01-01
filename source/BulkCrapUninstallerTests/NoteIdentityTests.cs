#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("RefactorRegression")]
public sealed class NoteIdentityTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-identity-");
    private string FileName => Path.Combine(_root.FullName, "notes.xml");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static App Registration(string hive) => new()
    {
        DisplayName = hive, RegistryKeyName = "Sample_is1", IsRegistered = true,
        RegistryPath = hive + @"\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sample_is1"
    };

    private static void Publish(CustomNotesManager store, params App[] rows) =>
        store.BeginTransferSession().Apply(rows, e => throw e, CancellationToken.None);

    [TestMethod, TestCategory("BCU-81")]
    [DataRow(false)]
    [DataRow(true)]
    public void DifferentHivesShareNeitherEditsNorAmbiguousImports(bool legacy)
    {
        var store = new CustomNotesManager(FileName);
        if (legacy) store.SetNotes(["Sample_is1"], "old");
        var a = Registration("HKEY_CURRENT_USER");
        var b = Registration("HKEY_LOCAL_MACHINE");
        Assert.AreNotEqual(a.GetCacheId(), b.GetCacheId());
        Assert.AreEqual(a.GetCacheId(), Registration("hkey_current_user").GetCacheId());
        Publish(store, a, b);
        Assert.AreEqual("", a.CustomNote);
        Assert.AreEqual("", b.CustomNote);
        foreach (var row in new[] { a, b })
        {
            using var editor = DesktopNoteUpdates.CreateEditor([row], (keys, text) =>
                DesktopNoteUpdates.TrySave(store, keys, text, [a, b], e => throw e));
            editor.Opacity = 0;
            editor.Show();
            editor.NoteText = row.DisplayName;
            ((Button)editor.AcceptButton!).PerformClick();
            editor.Close();
            if (ReferenceEquals(row, a)) Assert.AreEqual("", b.CustomNote);
        }

        var first = Registration("HKEY_CURRENT_USER");
        var second = Registration("HKEY_LOCAL_MACHINE");
        Publish(store, second, first);
        Assert.AreEqual(a.DisplayName, first.CustomNote);
        Assert.AreEqual(b.DisplayName, second.CustomNote);
        if (legacy) Assert.AreEqual("old", store.Load()["Sample_is1"]);
    }

    [TestMethod, TestCategory("BCU-81")]
    public void AnExplicitSharedIdStillWorksAfterAClear()
    {
        var store = new CustomNotesManager(FileName);
        var row = Registration("HKEY_CURRENT_USER");
        store.SetNotes([row.GetCacheId()], "old");
        Publish(store, row);
        Assert.AreEqual("old", row.CustomNote);
        store.SetNotes([row.GetCacheId()], null);
        var next = Registration("HKEY_CURRENT_USER");
        Publish(store, next);
        Assert.AreEqual("", next.CustomNote);
        row.CacheIdOverride = next.CacheIdOverride = "shared";
        store.SetNotes(["shared"], "manual");
        Publish(store, row, next);
        Assert.AreEqual("manual", row.CustomNote);
        Assert.AreEqual("manual", next.CustomNote);
    }

    [TestMethod, TestCategory("BCU-83")]
    [DataRow("new", false)]
    [DataRow("", false)]
    [DataRow("new", true)]
    [DataRow("", true)]
    public void ConcurrentChangeSurvivesAnUnchangedOrConflictingEditor(string external, bool change)
    {
        var store = new CustomNotesManager(FileName);
        store.SetNotes(["a", "b"], "first");
        App[] rows = [new() { CacheIdOverride = "a" }, new() { CacheIdOverride = "b" }];
        Publish(store, rows);
        Exception? failure = null;
        using var editor = DesktopNoteUpdates.CreateEditor(rows, (keys, text) =>
            DesktopNoteUpdates.TrySave(store, keys, text, rows, e => failure = e));
        editor.Opacity = 0;
        editor.Show();
        new CustomNotesManager(FileName).SetNotes(["b"], external);
        var before = File.ReadAllBytes(FileName);
        editor.NoteText = change ? "draft" : "first";
        ((Button)editor.AcceptButton!).PerformClick();
        editor.Close();
        Assert.AreEqual(change, editor.Visible);
        if (change)
        {
            Assert.IsInstanceOfType<IOException>(failure);
            Assert.AreEqual("draft", editor.NoteText);
            ((Button)editor.CancelButton!).PerformClick();
            editor.Close();
        }
        else Assert.IsNull(failure);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(FileName));
        Assert.AreEqual("first", store.Load()["a"]);
        Assert.AreEqual(external, store.Load().GetValueOrDefault("b", ""));
    }

    [TestMethod, TestCategory("BCU-90")]
    [DataRow(true, "my note")]
    [DataRow(false, "my note")]
    [DataRow(true, "")]
    [DataRow(false, "")]
    public void MergingFromEitherDirectionPreservesThePriorKeyAndExplicitEdits(bool reverse, string edit)
    {
        var store = new CustomNotesManager(FileName);
        var old = new App { DisplayName = "Sample", InstallLocation = _root.FullName };
        var stable = new App { DisplayName = "Sample", InstallLocation = _root.FullName, RatingId = "stable" };
        store.SetNotes([old.GetCacheId()], "previous");
        store.SetNotes([old.GetCacheId()], edit);
        var session = store.BeginTransferSession();
        var target = reverse ? stable : old;
        ApplicationEntryMerger.CopyMissingInformation(target, reverse ? old : stable, session.Record);
        session.Apply([target], e => throw e, CancellationToken.None);
        Assert.AreEqual("stable", target.GetCacheId());
        Assert.AreEqual(edit, target.CustomNote);
        store.SetNotes(["other"], "a much longer default");
        var next = store.BeginTransferSession();
        next.Record("other", "stable");
        Assert.AreEqual(edit, next.Commit().GetValueOrDefault("stable", ""));
    }

    [TestMethod, TestCategory("BCU-81")]
    [DataRow(true)]
    [DataRow(false)]
    public void ScanningOneOrBothHivesNeverReassignsAnUnscopedKey(bool ambiguous)
    {
        var store = new CustomNotesManager(FileName);
        store.SetNotes(["Sample_is1"], "old");
        var before = File.ReadAllBytes(FileName);
        var first = Registration("HKEY_CURRENT_USER");
        if (ambiguous) Publish(store, first, Registration("HKEY_LOCAL_MACHINE"));
        else Publish(store, first);
        Assert.AreEqual("", first.CustomNote);
        var other = Registration("HKEY_LOCAL_MACHINE");
        Publish(new CustomNotesManager(FileName), other);
        Assert.AreEqual("", other.CustomNote);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(FileName));
    }

    [TestMethod, TestCategory("BCU-83")]
    [DataRow("")]
    [DataRow("factory text")]
    public void ReusedRowsLoseTheStoredOverlayAfterAnotherWriterClearsIt(string supplied)
    {
        var store = new CustomNotesManager(FileName);
        var row = new App { CacheIdOverride = "x", CustomNote = supplied };
        store.SetNotes(["x"], "persisted");
        Publish(store, row);
        Assert.AreEqual("persisted", row.CustomNote);
        new CustomNotesManager(FileName).SetNotes(["x"], null);
        Publish(store, row);
        Assert.AreEqual(supplied, row.CustomNote);
        using var editor = DesktopNoteUpdates.CreateEditor([row], (_, _) => throw new AssertFailedException());
        editor.Opacity = 0;
        editor.Show();
        ((Button)editor.AcceptButton!).PerformClick();
        editor.Close();
        Assert.IsFalse(store.Load().ContainsKey("x"));
    }
}
