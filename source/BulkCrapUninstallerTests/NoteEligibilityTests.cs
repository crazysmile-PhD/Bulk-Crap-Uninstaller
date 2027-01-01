#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-62")]
public sealed class NoteEligibilityTests
{
    [TestMethod]
    [DataRow(2, 0)]
    [DataRow(1, 1)]
    [DataRow(0, 2)]
    [DataRow(0, 1)]
    [DataRow(1, 0)]
    public void TheEditorShowsTheNumberOfWritableRowsBeforeSaving(int writable, int missing)
    {
        var entries = Enumerable.Range(0, writable + missing).Select(i => new ApplicationUninstallerEntry
        {
            DisplayName = "Sample",
            CacheIdOverride = i < writable ? "shared-id" : null,
            CustomNote = i < writable ? "original" : "no identifier"
        }).ToList();
        HashSet<string>? saved = null;
        using var dialog = DesktopNoteUpdates.CreateEditor(entries, (ids, _) => { saved = ids.Keys.ToHashSet(); return true; });
        dialog.Opacity = 0;
        dialog.Show();
        var ok = (Button)dialog.Controls.Find("btnOk", true).Single();
        var text = (TextBox)dialog.Controls.Find("txtNote", true).Single();
        Assert.AreEqual(writable != 0, ok.Enabled);
        Assert.AreEqual(writable == 0, text.ReadOnly);
        if (writable > 0) Assert.AreEqual("original", dialog.NoteText);
        var message = dialog.Controls.OfType<Label>().Single();
        Assert.IsTrue(message.Visible);
        StringAssert.Contains(message.Text, $"{writable} / {entries.Count}", StringComparison.Ordinal);
        Assert.AreEqual(missing > 0, message.Text.Contains(Localisable.NoteNoIdentifier, StringComparison.Ordinal));
        Assert.IsFalse(message.Bounds.IntersectsWith(text.Bounds));
        if (writable > 0) dialog.NoteText = "updated";
        ok.PerformClick();
        dialog.Close();
        if (writable > 0)
        {
            Assert.IsNotNull(saved);
            Assert.IsTrue(saved.SetEquals(["shared-id"]));
        }
        else Assert.IsNull(saved);
    }

    [TestMethod]
    public void APartiallyWritableSelectionOnlyUpdatesTheIdentifiableRowsAndTheirStoredNote()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-note-coverage-");
        try
        {
            var store = new CustomNotesManager(Path.Combine(folder.FullName, "notes.xml"));
            store.SetNotes(["target"], "before");
            store.SetNotes(["other"], "unrelated");
            var writable = new ApplicationUninstallerEntry { CacheIdOverride = "target", CustomNote = "before" };
            var duplicate = new ApplicationUninstallerEntry { CacheIdOverride = "target", CustomNote = "before" };
            var unavailable = new ApplicationUninstallerEntry { CustomNote = "cannot persist" };
            var other = new ApplicationUninstallerEntry { CacheIdOverride = "other", CustomNote = "unrelated" };
            using var dialog = DesktopNoteUpdates.CreateEditor([unavailable, writable, duplicate], (ids, text) =>
                DesktopNoteUpdates.TrySave(store, ids, text, [writable, duplicate, unavailable, other], _ => Assert.Fail()));
            dialog.Opacity = 0;
            dialog.Show();
            Assert.AreEqual("before", dialog.NoteText);
            dialog.NoteText = "revised";
            ((Button)dialog.AcceptButton!).PerformClick();
            dialog.Close();
            Assert.AreEqual("revised", writable.CustomNote);
            Assert.AreEqual("revised", duplicate.CustomNote);
            Assert.AreEqual("cannot persist", unavailable.CustomNote);
            Assert.AreEqual("unrelated", other.CustomNote);
            var stored = store.Load();
            Assert.HasCount(2, stored);
            Assert.AreEqual("revised", stored["target"]);
            Assert.AreEqual("unrelated", stored["other"]);
        }
        finally { folder.Delete(true); }
    }
}
