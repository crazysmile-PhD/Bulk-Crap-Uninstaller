#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P1Regression")]
public sealed class NoteEditorTests
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-note-editor-");

    [TestCleanup]
    public void Cleanup() => _folder.Delete(true);

    private sealed class Editor(Func<string, bool> save) : CustomNoteDialog("Example", "before", save)
    {
        internal bool Accept(DialogResult result = DialogResult.OK)
        {
            DialogResult = result;
            var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
            OnFormClosing(closing);
            return !closing.Cancel;
        }
    }

    [TestMethod]
    [DataRow("truncated")]
    [DataRow("invalid text")]
    [DataRow("null entry")]
    [DataRow("duplicate id")]
    public void AFailedEditKeepsTheOriginalFileAndTextForRetry(string error)
    {
        var path = Path.Combine(_folder.FullName, "CustomNotes.xml");
        var store = new CustomNotesManager(path);
        var app = new ApplicationUninstallerEntry { CacheIdOverride = "target", CustomNote = "before" };
        var other = new ApplicationUninstallerEntry { CacheIdOverride = "other", CustomNote = "keep" };
        store.SetNotes(["target"], "before");
        store.SetNotes(["other"], "keep");
        var valid = File.ReadAllBytes(path);
        switch (error)
        {
            case "truncated": File.WriteAllText(path, "<broken"); break;
            case "null entry":
                File.WriteAllText(path, """<ArrayOfNoteEntry xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"><NoteEntry xsi:nil="true" /></ArrayOfNoteEntry>""");
                break;
            case "duplicate id":
                CustomNotesManager.WriteToFile(path, [new() { CacheId = "target", Note = "one" },
                    new() { CacheId = "target", Note = "two" }]);
                break;
        }
        var original = File.ReadAllBytes(path);
        var reports = new List<Exception>();
        var ids = new Dictionary<string, string> { ["target"] = app.CustomNote };
        using var editor = new Editor(value => DesktopNoteUpdates.TrySave(store, ids, value,
            [app, other], reports.Add));
        var draft = error == "invalid text" ? "draft\u0001text" : "draft";
        editor.NoteText = draft;
        Assert.IsFalse(editor.Accept());
        Assert.HasCount(1, reports);
        Assert.AreEqual(draft, editor.NoteText);
        Assert.AreEqual("before", app.CustomNote);
        Assert.AreEqual("keep", other.CustomNote);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(path));

        File.WriteAllBytes(path, valid);
        editor.NoteText = "corrected";
        Assert.IsTrue(editor.Accept());
        Assert.HasCount(1, reports);
        Assert.AreEqual("corrected", app.CustomNote);
        Assert.AreEqual("corrected", store.Load()["target"]);
        Assert.AreEqual("keep", store.Load()["other"]);
    }

    [TestMethod]
    public void CancellingDoesNotAttemptToWriteTheDraft()
    {
        using var editor = new Editor(_ => throw new AssertFailedException());
        editor.NoteText = "draft";
        Assert.IsTrue(editor.Accept(DialogResult.Cancel));
    }
}
