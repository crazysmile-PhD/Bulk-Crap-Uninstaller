using System;
using System.IO;
using System.Linq;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfApplicationListTests
{
    [TestMethod]
    public void MatcherPreservesIncludeExcludeAndConditionSemantics()
    {
        var list = new UninstallList(new[]
        {
            new Filter("include", false, new FilterCondition("alpha", ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.DisplayName)),
                new FilterCondition("vendor", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.Publisher))),
            new Filter("exclude", true, new FilterCondition("blocked", ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.DisplayName)))
        });
        var apps = new[]
        {
            new ApplicationUninstallerEntry { DisplayName = "Alpha App", Publisher = "Vendor" },
            new ApplicationUninstallerEntry { DisplayName = "Alpha blocked", Publisher = "Vendor" },
            new ApplicationUninstallerEntry { DisplayName = "Alpha App", Publisher = "Other" },
            new ApplicationUninstallerEntry { DisplayName = "Other", Publisher = null }
        };
        var matcher = ApplicationListService.CreateMatcher(list);
        foreach (var app in apps) Assert.AreEqual(list.TestEntry(app) == true, matcher(app));
        CollectionAssert.AreEqual(new[] { apps[0] }, ApplicationListService.FindMatches(list, apps).ToArray());
    }

    [TestMethod]
    public void ExportedListRoundTripsAndUsesExactApplicationIdentity()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-wpf-list-");
        try
        {
            var a = new ApplicationUninstallerEntry { DisplayName = "Alpha", Publisher = "Vendor", RegistryKeyName = "app-one" };
            var b = new ApplicationUninstallerEntry { DisplayName = "Alpha Extra", Publisher = "Vendor", RegistryKeyName = "app-two" };
            var path = Path.Combine(folder.FullName, "list.xml");
            ApplicationListService.ExportList(path, new[] { a });
            var imported = ApplicationListService.Import(path);
            CollectionAssert.AreEqual(new[] { a }, ApplicationListService.FindMatches(imported, new[] { a, b }).ToArray());
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    public void ImportRejectsUnknownTargetFieldsInsteadOfSearchingAllFields()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-wpf-list-");
        try
        {
            var condition = new FilterCondition("alpha", ComparisonMethod.Contains, "UnknownField");
            var list = new UninstallList(new[] { new Filter("unknown", false, condition) });
            var path = Path.Combine(folder.FullName, "list.xml");
            list.SaveToFile(path);

            Assert.AreEqual("UnknownField", condition.TargetPropertyId);
            Assert.IsNull(condition.TestEntry(new ApplicationUninstallerEntry { DisplayName = "alpha" }));
            Assert.Throws<InvalidDataException>(() => ApplicationListService.FindMatches(
                ApplicationListService.Import(path), new[] { new ApplicationUninstallerEntry { DisplayName = "alpha" } }));
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    public void InvalidRegexIsRejectedBeforeMatching()
    {
        var list = new UninstallList(new[] { new Filter("invalid", false,
            new FilterCondition("(", ComparisonMethod.Regex, nameof(ApplicationUninstallerEntry.DisplayName))) });
        Assert.Throws<ArgumentException>(() => ApplicationListService.CreateMatcher(list));
    }
}
