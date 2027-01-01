#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-69")]
public sealed class MixedNoteTests
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("bcu-mixed-notes-");

    [TestCleanup]
    public void Cleanup() => _dir.Delete(true);

    [TestMethod]
    [DataRow("first", "second", false)]
    [DataRow("", "second", false)]
    [DataRow("first", "", false)]
    [DataRow("first", "second", true)]
    public void ConfirmingAnEmptyMixedEditorPreservesAllValues(string first, string second, bool undo)
    {
        var path = Path.Combine(_dir.FullName, "CustomNotes.xml");
        var store = new CustomNotesManager(path);
        store.SetNotes(["a"], first);
        store.SetNotes(["b"], second);
        var original = File.ReadAllBytes(path);
        ApplicationUninstallerEntry[] rows =
        [
            new() { CacheIdOverride = "a", CustomNote = first },
            new() { CacheIdOverride = "b", CustomNote = second }
        ];
        var calls = 0;
        using var dialog = DesktopNoteUpdates.CreateEditor(rows, (ids, text) =>
        {
            calls++;
            return DesktopNoteUpdates.TrySave(store, ids, text, rows, e => throw e);
        });
        dialog.Opacity = 0;
        dialog.Show();
        Assert.AreEqual(string.Empty, dialog.NoteText);
        if (undo)
        {
            dialog.NoteText = "temporary";
            dialog.NoteText = string.Empty;
        }
        ((Button)dialog.AcceptButton!).PerformClick();
        dialog.Close();
        CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
        Assert.AreEqual(0, calls);
        Assert.AreEqual(first, rows[0].CustomNote);
        Assert.AreEqual(second, rows[1].CustomNote);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ClearIsExplicitAndCanBeRevoked(bool clear, bool revoke)
    {
        ApplicationUninstallerEntry[] rows =
        [
            new() { CacheIdOverride = "a", CustomNote = "first" },
            new() { CacheIdOverride = "b", CustomNote = "second" },
            new() { CacheIdOverride = "b", CustomNote = "second" },
            new() { CustomNote = "unavailable" }
        ];
        string? saved = null;
        using var dialog = DesktopNoteUpdates.CreateEditor(rows, (ids, text) =>
        {
            Assert.IsTrue(ids.Keys.ToHashSet().SetEquals(["a", "b"]));
            saved = text;
            return true;
        });
        dialog.Opacity = 0;
        dialog.Show();
        var option = dialog.Controls.OfType<CheckBox>().Single();
        var editor = dialog.Controls.OfType<TextBox>().Single();
        Assert.IsFalse(option.Checked);
        Assert.IsFalse(option.Bounds.IntersectsWith(editor.Bounds));
        dialog.NoteText = "draft";
        option.Checked = clear;
        Assert.AreEqual(clear, editor.ReadOnly);
        if (revoke) option.Checked = false;
        ((Button)dialog.AcceptButton!).PerformClick();
        dialog.Close();
        Assert.AreEqual(clear && !revoke ? string.Empty : "draft", saved);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ExplicitClearCanBeCancelledOrRetriedAfterAFailedWrite(bool cancel)
    {
        ApplicationUninstallerEntry[] rows =
        [
            new() { CacheIdOverride = "a", CustomNote = "first" },
            new() { CacheIdOverride = "b", CustomNote = "second" }
        ];
        var calls = 0;
        using var dialog = DesktopNoteUpdates.CreateEditor(rows, (_, text) =>
        {
            Assert.AreEqual(string.Empty, text);
            return ++calls == 2;
        });
        dialog.Opacity = 0;
        dialog.Show();
        var option = dialog.Controls.OfType<CheckBox>().Single();
        option.Checked = true;
        if (!cancel)
        {
            ((Button)dialog.AcceptButton!).PerformClick();
            dialog.Close();
            Assert.IsTrue(dialog.Visible);
            Assert.IsTrue(option.Checked);
        }
        ((Button)(cancel ? dialog.CancelButton! : dialog.AcceptButton!)).PerformClick();
        dialog.Close();
        Assert.IsFalse(dialog.Visible);
        Assert.AreEqual(cancel ? 0 : 2, calls);
    }
}
