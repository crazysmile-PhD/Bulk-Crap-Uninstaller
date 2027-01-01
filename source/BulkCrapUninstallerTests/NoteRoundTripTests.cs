#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class NoteRoundTripTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-notes-");
    private CustomNotesManager OpenStore() => new(Path.Combine(_root.FullName, "notes.xml"));

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private void Save(App[] rows, string text, Action? beforeSave = null)
    {
        using var editor = DesktopNoteUpdates.CreateEditor(rows, (keys, draft) =>
            DesktopNoteUpdates.TrySave(OpenStore(), keys, draft, rows, e => throw e));
        editor.Opacity = 0;
        editor.Show();
        editor.NoteText = text;
        beforeSave?.Invoke();
        ((Button)editor.AcceptButton!).PerformClick();
        editor.Close();
        Assert.IsFalse(editor.Visible);
    }

    [TestMethod, TestCategory("BCU-105")]
    [DataRow("\r\n", false)]
    [DataRow("\r", true)]
    [DataRow("\n", true)]
    [DataRow("\r\n", true)]
    public void ASecondEditMatchesXmlWithoutRefreshing(string newline, bool batch)
    {
        App row = new() { CacheIdOverride = "a" };
        Save([row], "one" + newline + "two");
        Assert.AreEqual("one\ntwo", OpenStore().Load()["a"]);
        Assert.AreEqual(OpenStore().Load()["a"], row.CustomNote);
        Save(batch ? [new() { CacheIdOverride = "b" }, row] : [row], "updated");
        Assert.AreEqual("updated", OpenStore().Load()["a"]);
        Assert.AreEqual(batch, OpenStore().Load().ContainsKey("b"));
    }

    [TestMethod, TestCategory("BCU-105")]
    public void NormalizingTheLineBreakDoesNotHideARealConflict()
    {
        OpenStore().SetNotes(["a"], "line\nchanged");
        var before = new Dictionary<string, string> { ["a"] = "line\r\nold" };
        Assert.Throws<IOException>(() => OpenStore().EditNotes(before, "new"));
        Assert.AreEqual("line\nchanged", OpenStore().Load()["a"]);
    }

    private App Scan(params bool[] sources) => Merge(sources.Select(stable =>
        new App { DisplayName = "Product", InstallLocation = _root.FullName, RatingId = stable ? "stable" : null }));

    private App Merge(IEnumerable<App> sources)
    {
        var session = OpenStore().BeginTransferSession();
        var rows = new List<App>();
        foreach (var next in sources)
            ApplicationEntryMerger.MergeResults(rows, [next], null, session.Record);
        session.Apply(rows, e => throw e, default);
        return rows.Single();
    }

    [TestMethod, TestCategory("BCU-106")]
    [DataRow(true, "")]
    [DataRow(false, "")]
    [DataRow(true, "new")]
    [DataRow(false, "a much longer revision")]
    public void SwitchingSourcesDoesNotRestoreAStaleCopy(bool changeMerged, string edit)
    {
        Save([Scan(false)], "initial");
        var merged = Scan(false, true);
        Assert.AreEqual("initial", merged.CustomNote);
        Save([changeMerged ? merged : Scan(false)], edit);
        Assert.AreEqual(edit, Scan(false).CustomNote);
        Assert.AreEqual(edit, Scan(true, false).CustomNote);
        Assert.AreEqual(edit, Scan(true).CustomNote);
        Assert.IsFalse(File.ReadAllText(Path.Combine(_root.FullName, "notes.xml")).Contains("initial", StringComparison.Ordinal));
    }

    [TestMethod, TestCategory("BCU-107")]
    [DataRow("")]
    [DataRow("mine")]
    public void AnExplicitChoiceBeatsALongerUneditedTarget(string edit)
    {
        OpenStore().SetNotes(["stable"], "long factory default");
        var app = Scan(false);
        Save([app], "first");
        Save([app], edit);
        Assert.AreEqual(edit, Scan(true, false).CustomNote);
        Assert.AreEqual(edit, Scan(false, true).CustomNote);
    }

    [TestMethod, TestCategory("BCU-108")]
    public void SingleSaveProtectsTextThatJustArrivedFromAnotherSource()
    {
        OpenStore().SetNotes(["short"], "mine");
        OpenStore().SetNotes(["other"], "longer factory note");
        var pending = OpenStore().BeginTransferSession();
        pending.Record("short", "a");
        Save([new() { CacheIdOverride = "a" }], "mine", () => pending.Commit());
        var later = OpenStore().BeginTransferSession();
        later.Record("other", "a");
        Assert.AreEqual("mine", later.Commit()["a"]);
        Assert.AreEqual("mine", OpenStore().Load()["a"]);
    }

    [TestMethod, TestCategory("BCU-106")]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEditFirstMadeOnTheStableKeySurvivesAFallbackScan(bool startMerged)
    {
        var first = startMerged ? Scan(true, false) : Scan(true);
        Save([first], "manual");
        if (!startMerged) Assert.AreEqual("manual", Scan(true, false).CustomNote);
        var fallback = Scan(false);
        Assert.AreEqual("manual", fallback.CustomNote);
        Save([fallback], "");
        Assert.AreEqual("", Scan(true).CustomNote);
    }

    [TestMethod, TestCategory("BCU-106")]
    [DataRow(true, true, "")]
    [DataRow(false, true, "revised")]
    [DataRow(true, false, "")]
    [DataRow(true, false, "revised")]
    [DataRow(false, false, "revised")]
    public void ALongerNameKeepsTheOriginalFallbackKey(bool longerFirst, bool registered, string edit)
    {
        var product = Guid.NewGuid();
        App ScanNames(params bool[] names) => Merge(names.Select(longer => new App
        {
            DisplayName = longer ? "Product 1.0" : "Product",
            InstallLocation = _root.FullName,
            RatingId = longer && registered ? "stable" : null,
            BundleProviderKey = product
        }));

        Save([ScanNames(false)], "initial");
        Assert.AreEqual("initial", ScanNames(longerFirst, !longerFirst).CustomNote);
        Save([ScanNames(false)], edit);
        Assert.AreEqual(edit, ScanNames(longerFirst, !longerFirst).CustomNote);
        Assert.AreEqual(edit, ScanNames(true).CustomNote);
    }

    [TestMethod, TestCategory("BCU-106")]
    public void ChangingTheFallbackDuringTheFirstMergedEditDoesNotCreateConflictingCopies()
    {
        var merged = Scan(true, false);
        Save([Scan(false)], "newer");
        var original = new Dictionary<string, string> { [merged.GetCacheId()!] = merged.CustomNote };
        Assert.Throws<IOException>(() => OpenStore().EditNotes(original, "draft", [merged]));
        Assert.IsFalse(OpenStore().Load().ContainsKey("stable"));
        Assert.AreEqual("newer", Scan(false, true).CustomNote);
        Assert.AreEqual("newer", Scan(false).CustomNote);
    }

    [TestMethod, TestCategory("BCU-106")]
    public void TheSameConcurrentFirstEditStillLinksBothKeys()
    {
        var merged = Scan(true, false);
        Save([Scan(false)], "same");
        Save([merged], "same");
        Save([merged], "next");
        Assert.AreEqual("next", Scan(false).CustomNote);
    }

    [TestMethod, TestCategory("BCU-106")]
    public void AmbiguousFallbackDoesNotBelongToEitherRegistryHive()
    {
        var fallback = Scan(false);
        Save([fallback], "personal");
        var a = new App { DisplayName = fallback.DisplayName, InstallLocation = _root.FullName, RegistryPath = @"HKCU\Software\App" };
        var b = new App { DisplayName = fallback.DisplayName, InstallLocation = _root.FullName, RegistryPath = @"HKLM\Software\App" };
        var session = OpenStore().BeginTransferSession();
        session.Record(fallback.GetCacheId(), a.GetCacheId());
        session.Apply([b, a], e => throw e, default);
        Assert.AreEqual("", a.CustomNote);
        Assert.AreEqual("", b.CustomNote);
        Save([a], "machine one");
        Assert.AreEqual("personal", Scan(false).CustomNote);
    }

    [TestMethod, TestCategory("BCU-106")]
    [DataRow(true)]
    [DataRow(false)]
    public void AConcurrentMergeCannotHideAConflictOnTheOtherSelectedKey(bool reverse)
    {
        var store = OpenStore();
        var fallback = Scan(false);
        Save([fallback], "one");
        store.SetNotes(["stable"], "two");
        var original = new Dictionary<string, string>();
        if (reverse) original["stable"] = "two";
        original[fallback.GetCacheId()!] = "one";
        original["stable"] = "two";
        Assert.AreEqual("one", Scan(false, true).CustomNote);
        Assert.Throws<IOException>(() => store.EditNotes(original, "draft"));
        Assert.AreEqual("one", store.Load()["stable"]);
    }

    [TestMethod, TestCategory("BCU-106")]
    public void DifferentManualNotesAreNotJoined()
    {
        Save([Scan(false)], "separate");
        Save([Scan(true)], "mine");
        var merged = Scan(false, true);
        Assert.AreEqual("mine", merged.CustomNote);
        Save([merged], "revised");
        Assert.AreEqual("separate", Scan(false).CustomNote);
    }
}
