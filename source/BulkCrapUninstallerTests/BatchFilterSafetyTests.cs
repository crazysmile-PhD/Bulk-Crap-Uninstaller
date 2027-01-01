using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class BatchFilterSafetyTests
{
    private static ApplicationUninstallerEntry App(string? path = null) =>
        new() { DisplayName = "Foo", InstallLocation = path, Publisher = "Example" };

    private static FilterCondition Name(string text = "Foo") =>
        new(text, ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.DisplayName));

    [TestMethod]
    public void ASelectionRoundTripsAsIdentityRulesInsteadOfRunningSavedCommandText()
    {
        var editor = new UninstallList([new Filter("custom", true, Name("Other"))]);
        var first = App(@"C:\Apps\Foo");
        first.RegistryPath = @"HKCU\Software\Vendor\Foo";
        first.UninstallString = "first.exe & echo do-not-export";
        first.QuietUninstallString = "second.exe & echo do-not-export";
        editor.AddApplications([first], true);
        var selection = UninstallList.FromSelection([first, first]);
        Assert.IsNotNull(selection);
        Assert.HasCount(1, selection.Filters);
        Assert.AreEqual(false, editor.TestEntry(first));
        var path = Path.GetTempFileName();
        try
        {
            selection.SaveToFile(path);
            Assert.DoesNotContain("do-not-export", File.ReadAllText(path));
            var saved = UninstallList.ReadFromFile(path);
            Assert.AreEqual(true, saved.TestEntry(first));
            var other = App(@"C:\Apps\Foo");
            other.RegistryPath = @"HKLM\Software\Vendor\Foo";
            Assert.AreEqual(false, saved.TestEntry(other));
            other.RegistryPath = first.RegistryPath;
            other.InstallLocation = @"C:\Apps\FooBar";
            Assert.AreEqual(false, saved.TestEntry(other));
            Assert.HasCount(2, editor.Filters);
            Assert.AreEqual(false, editor.TestEntry(first));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void ExportStopsOnProtectedAndNameOnlyRowsWithoutSilentlyDroppingPartOfABatch()
    {
        var first = App(@"C:\Apps\Foo");
        var second = App(@"C:\Tools\Foo");
        second.IsProtected = true;
        Assert.IsNull(UninstallList.FromSelection([]));
        Assert.IsNull(UninstallList.FromSelection([first, App()]));
        Assert.IsNull(UninstallList.FromSelection([first, second]));
        second.IsProtected = false;
        Assert.IsNotNull(UninstallList.FromSelection([first, second]));
    }

    [TestMethod]
    public void InvertingAnImpossibleBooleanDoesNotCreateAnImplicitIncludeAll()
    {
        var legacy = new FilterCondition("!", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned))
        {
            InvertResults = true
        };
        var list = new UninstallList([new Filter("Include all", false, legacy)]);
        Assert.IsFalse(list.CanUninstall);
        Assert.AreEqual(false, list.TestEntry(App()));
        legacy.FilterText = "true";
        Assert.IsTrue(list.CanUninstall);
        Assert.AreEqual(true, list.TestEntry(App()));
    }

    [TestMethod]
    public void AnUnnamedEntryDoesNotBecomeAnUninstallerKindOnlyRule()
    {
        var list = new UninstallList();
        list.AddApplications([new ApplicationUninstallerEntry()], false);
        Assert.IsFalse(list.CanUninstall);
        Assert.IsEmpty(list.Filters);
    }

    [TestMethod]
    public void GeneratedSelectionsRequireTheSameInstallationAndKeepCustomRules()
    {
        var first = App(@"C:\Apps\Foo");
        var second = App(@"C:\Apps\FooBar");
        var custom = new Filter("Foo", true, Name("Unrelated"));
        var list = new UninstallList([custom]);
        list.AddApplications([first, first], false);
        Assert.HasCount(2, list.Filters);
        Assert.AreSame(custom, list.Filters[0]);
        Assert.IsTrue(list.CanUninstall);
        Assert.AreEqual(true, list.TestEntry(first));
        Assert.AreEqual(false, list.TestEntry(second));
        Assert.AreEqual(false, list.TestEntry(App()));

        list.AddApplications([second], false);
        list.AddApplications([first], true);
        Assert.HasCount(3, list.Filters);
        Assert.AreEqual(false, list.TestEntry(first));
        Assert.AreEqual(true, list.TestEntry(second));
        Assert.AreSame(custom, list.Filters[0]);
    }

    [TestMethod]
    [TestCategory("BCU-103")]
    [DataRow(null)]
    [DataRow("  ")]
    public void QuietOnlySelectionsKeepSameNameApplicationsSeparate(string? ordinary)
    {
        var first = App();
        first.UninstallString = ordinary;
        first.QuietUninstallString = @"C:\One\remove.exe /quiet";
        var other = App();
        other.QuietUninstallString = @"C:\Two\remove.exe /quiet";
        var list = new UninstallList();
        list.AddApplications([first], false);

        var path = Path.GetTempFileName();
        try
        {
            list.SaveToFile(path);
            var saved = UninstallList.ReadFromFile(path);
            Assert.IsTrue(saved.CanUninstall);
            Assert.AreEqual(true, saved.TestEntry(first));
            Assert.AreEqual(false, saved.TestEntry(other));
            saved.AddApplications([other], true);
            Assert.HasCount(2, saved.Filters);
            Assert.AreEqual(true, saved.TestEntry(first));
            Assert.AreEqual(false, saved.TestEntry(other));
            Assert.IsFalse(UninstallList.CanExport(first));
        }
        finally { File.Delete(path); }
    }

    [TestMethod, TestCategory("BCU-103")]
    [DataRow("product")]
    [DataRow("location")]
    [DataRow("normal")]
    [DataRow("quiet")]
    public void SavedSelectionOnlyMatchesTheSelectedProduct(string identity)
    {
        var directory = identity is "product" or "location" ? @"C:\Shared" : null;
        var first = App(directory);
        var other = App(directory);
        if (identity == "product")
        {
            first.BundleProviderKey = Guid.NewGuid();
            other.BundleProviderKey = Guid.NewGuid();
        }
        else
        {
            const string command = @"C:\Shared\remove.exe /app ";
            if (identity == "quiet")
            {
                first.QuietUninstallString = command + "Editor";
                other.QuietUninstallString = command + "editor";
            }
            else
            {
                first.UninstallString = command + "Editor";
                other.UninstallString = command + (directory == null ? "editor" : "Viewer");
            }
        }

        var list = new UninstallList();
        list.AddApplications([first], false);
        var path = Path.GetTempFileName();
        try
        {
            list.SaveToFile(path);
            var restored = UninstallList.ReadFromFile(path);
            Assert.AreEqual(true, restored.TestEntry(first));
            Assert.AreEqual(false, restored.TestEntry(other));
            Assert.IsTrue(restored.AddApplications([other], true));
            Assert.HasCount(2, restored.Filters);
            Assert.AreEqual(true, restored.TestEntry(first));
            Assert.AreEqual(false, restored.TestEntry(other));
        }
        finally { File.Delete(path); }
    }

    [TestMethod, TestCategory("BCU-103")]
    public void CommandPathSpellingDoesNotCreateAnExtraRule()
    {
        var app = App();
        app.QuietUninstallString = @"C:\Shared\Remove.exe /app Editor";
        var list = new UninstallList();
        Assert.IsTrue(list.AddApplications([app], false));
        app.QuietUninstallString = "\"c:\\shared\\remove.exe\" /app Editor";
        Assert.AreEqual(true, list.TestEntry(app));
        Assert.IsFalse(list.AddApplications([app], false));
        Assert.HasCount(1, list.Filters);
    }

    [TestMethod]
    public void RegistryScopeIsPartOfAnExplicitSelection()
    {
        var one = App();
        var two = App();
        one.RegistryPath = @"HKLM\Software\Vendor\Foo";
        two.RegistryPath = @"HKCU\Software\Vendor\Foo";
        var list = new UninstallList();
        list.AddApplications([one], false);
        Assert.AreEqual(true, list.TestEntry(one));
        Assert.AreEqual(false, list.TestEntry(two));
    }

    [TestMethod]
    public void ExclusionsAreForBrowsingAndCannotAuthorizeBatchRemoval()
    {
        var exclude = new Filter("Exclude", true, Name("Bar"));
        var list = new UninstallList([exclude]);
        Assert.AreEqual(true, list.TestEntry(App()));
        Assert.IsFalse(list.CanUninstall);
        exclude.Enabled = false;
        Assert.IsNull(list.TestEntry(App()));
        Assert.IsFalse(list.CanUninstall);
        exclude.Enabled = true;
        list.Add(new Filter("Include", false, Name()) { Enabled = false });
        Assert.AreEqual(false, list.TestEntry(App()));
        Assert.IsFalse(list.CanUninstall);
        list.Filters[1].Enabled = true;
        list.Enabled = false;
        Assert.IsFalse(list.CanUninstall);
        Assert.IsNull(list.TestEntry(App()));
    }

    [TestMethod]
    public void MissingMetadataDoesNotSilentlyDropAnEnabledCondition()
    {
        var condition = new FilterCondition(@"C:\Apps\Foo", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.InstallLocation));
        var list = new UninstallList([new Filter("Both", false, Name(), condition)]);
        Assert.AreEqual(false, list.TestEntry(App()));
        condition.InvertResults = true;
        Assert.AreEqual(false, list.TestEntry(App()));
        condition.Enabled = false;
        Assert.AreEqual(true, list.TestEntry(App()));
        list.Filters[0].ComparisonEntries[0].Enabled = false;
        Assert.IsFalse(list.CanUninstall);
        Assert.AreEqual(false, list.TestEntry(App()));
    }

    [TestMethod]
    public void InvalidPatternsAndUnknownFieldsNeverMatchByInversion()
    {
        var condition = new FilterCondition("[", ComparisonMethod.Regex, null) { InvertResults = true };
        var list = new UninstallList([new Filter("All Foo", false, Name()), new Filter("Invalid", true, condition)]);
        Assert.IsFalse(list.CanUninstall);
        Assert.AreEqual(false, list.TestEntry(App()));
        Assert.Throws<ArgumentException>(() => condition.TargetPropertyId = "DisplayNane");
        condition.FilterText = "^Foo$";
        Assert.IsTrue(list.CanUninstall);
        Assert.AreEqual(true, list.TestEntry(App()));
        condition.FilterText = "^Other$";
        Assert.AreEqual(false, list.TestEntry(App()));
        condition.FilterText = "  ";
        Assert.IsFalse(list.CanUninstall);
    }

    [TestMethod]
    public void WordSearchInvalidatesCachedTermsAndCopiesInversionAndDisabledState()
    {
        var condition = new FilterCondition("Alpha Foo");
        Assert.AreEqual(true, condition.TestEntry(App()));
        condition.FilterText = "Alpha Bar";
        Assert.AreEqual(false, condition.TestEntry(App()));
        condition.InvertResults = true;
        condition.Enabled = false;
        var copy = (FilterCondition)condition.Clone();
        Assert.IsFalse(copy.Enabled);
        Assert.IsTrue(copy.InvertResults);
        copy.Enabled = true;
        Assert.AreEqual(true, copy.TestEntry(App()));
    }

    [TestMethod]
    [DataRow("<Exclude>false</Exclude>", "")]
    [DataRow("<TargetPropertyId>DisplayName</TargetPropertyId>", "")]
    [DataRow("DisplayName", "Nonexistent")]
    [DataRow("<Exclude>false</Exclude>", "<Exclude>false</Exclude><Exclude>true</Exclude>")]
    [DataRow("<Enabled>true</Enabled>", "<Unknown>true</Unknown>")]
    [DataRow("<ComparisonMethod>Equals</ComparisonMethod>", "<ComparisonMethod>123</ComparisonMethod>")]
    [DataRow("<FilterText>Foo</FilterText>", "<FilterText />")]
    [DataRow("<UninstallList>", "<!DOCTYPE UninstallList><UninstallList>")]
    public void CorruptedListCannotWidenScope(string original, string changed)
    {
        var path = Path.GetTempFileName();
        try
        {
            var list = new UninstallList([new Filter("Include", false, Name())]);
            list.SaveToFile(path);
            var xml = File.ReadAllText(path);
            Assert.Contains(original, xml);
            File.WriteAllText(path, xml.Replace(original, changed, StringComparison.Ordinal), Encoding.UTF8);
            Assert.Throws<InvalidDataException>(() => UninstallList.ReadFromFile(path));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void InvalidSaveKeepsTheLastUsableListAndUtf16RemainsReadable()
    {
        var path = Path.GetTempFileName();
        try
        {
            var list = new UninstallList([new Filter("Include", false, Name())]);
            list.SaveToFile(path);
            File.WriteAllText(path, File.ReadAllText(path), Encoding.Unicode);
            list.Filters[0].ComparisonEntries.Clear();
            Assert.Throws<InvalidDataException>(() => list.SaveToFile(path));
            var saved = UninstallList.ReadFromFile(path);
            Assert.IsTrue(saved.CanUninstall);
            Assert.AreEqual(true, saved.TestEntry(App()));
        }
        finally { File.Delete(path); }
    }
}
