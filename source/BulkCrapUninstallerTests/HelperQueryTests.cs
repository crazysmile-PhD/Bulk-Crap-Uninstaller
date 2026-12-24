using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class HelperQueryTests
{
    [TestMethod]
    public void SteamCleanupAndClientHandoffRequireAnExactPositiveAppId()
    {
        Assert.IsTrue(SteamFactory.TryGetAppId("steam app 123", out var appId));
        Assert.AreEqual(123u, appId);
        foreach (var value in new[] { null, "", "Steam", "Steam App 0", "Steam App -1", "Steam App +1",
                     "Steam App  123", "Steam App 123 ", "Steam App 123/other", "Steam App 4294967296" })
            Assert.IsFalse(SteamFactory.TryGetAppId(value, out _), value);
    }

    [TestMethod]
    public void CleanupRequirementsFollowTheActiveSourcesAndTheirExistingCommands()
    {
        var options = new ApplicationDiscoveryOptions();
        var expected = new[] { DiscoveryHelper.Oculus, DiscoveryHelper.Script, DiscoveryHelper.Steam,
            DiscoveryHelper.Store, DiscoveryHelper.WindowsUpdate };
        CollectionAssert.AreEqual(expected.Select(x => x.FileName).ToArray(),
            ApplicationUninstallerFactory.GetRequiredHelperFileNames(options).ToArray());
        CollectionAssert.AreEqual(new[] { "/query", "list", "l /i", "/query", "list" },
            expected.Select(x => x.Query).ToArray());

        var subset = new ApplicationDiscoveryOptions
        {
            ScanOculus = false, ScanStoreApps = false, ScanPreDefined = false
        };
        CollectionAssert.AreEqual(new[] { "SteamHelper.exe", "WinUpdateHelper.exe" },
            ApplicationUninstallerFactory.GetRequiredHelperFileNames(subset).ToArray());
    }

    [TestMethod]
    public void ProtocolReaderPreservesColonsUnicodeAndUnterminatedRecords()
    {
        const string output = "\r\nName: Game: 遊戲\r\nLocation: C:\\Apps\\Game\r\nKey:   \r\n\r\n\nName: 第二筆\nNote: a:b";
        var records = DiscoveryHelper.ParseRecords(output).ToArray();
        Assert.HasCount(2, records);
        Assert.AreEqual("Game: 遊戲", records[0]["Name"]);
        Assert.AreEqual(@"C:\Apps\Game", records[0]["Location"]);
        Assert.AreEqual(string.Empty, records[0]["Key"]);
        Assert.AreEqual("第二筆", records[1]["Name"]);
        Assert.AreEqual("a:b", records[1]["Note"]);
        Assert.IsFalse(DiscoveryHelper.ParseRecords("\n\r\n").Any());
    }

    [TestMethod]
    public void DuplicateFieldsAreRejectedInsteadOfSilentlyOverwritingAnEarlierValue()
    {
        Assert.Throws<ArgumentException>(() =>
            DiscoveryHelper.ParseRecords("Name: first\nName: second\n").ToList());
    }

    [TestMethod]
    public void SuccessfulQueriesPreserveEmptyAndNonemptyOutput()
    {
        Assert.AreEqual(string.Empty, DiscoveryHelper.CheckOutput("StoreAppHelper.exe", 0, string.Empty));
        const string output = "Name: 測試\r\n\r\n";
        Assert.AreEqual(output, DiscoveryHelper.CheckOutput("OculusHelper.exe", 0, output));
    }

    [TestMethod]
    public void MissingSteamIsOptionalOnlyDuringLocationProbe()
    {
        const int failure = 59;
        Assert.IsNull(DiscoveryHelper.CheckOutput("SteamHelper.exe", failure, "ignored", optionalProbe: true));
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("SteamHelper.exe", failure, string.Empty));
        const string directory = @"C:\Games\Steam";
        Assert.AreEqual(directory, DiscoveryHelper.CheckOutput("SteamHelper.exe", 0, directory, optionalProbe: true));
    }

    [TestMethod]
    public void SteamLocationAcceptsExistingDirectoriesContainingError()
    {
        var folder = Directory.CreateTempSubdirectory("BCU-TeRrOr Games-");
        try
        {
            Assert.AreEqual(folder.FullName, SteamFactory.ResolveSteamLocation(folder.FullName + "\\\r\n"));
            Assert.AreEqual(folder.Root.FullName, SteamFactory.ResolveSteamLocation(folder.Root.FullName));
            Assert.IsNull(SteamFactory.ResolveSteamLocation(Path.Combine(folder.FullName, "Missing")));
        }
        finally
        {
            folder.Delete();
        }
    }

    [TestMethod]
    public void SteamLocationRejectsDiagnosticsAndRelativePaths()
    {
        foreach (var output in new[] { null, " \r\n", "Error: Steam not installed", ".", @"C:Steam",
                     Environment.CurrentDirectory + "\r\nError: unexpected output" })
            Assert.IsNull(SteamFactory.ResolveSteamLocation(output), output);
    }

    [TestMethod]
    public void FailedQueryReportsExitCodeAndDiscardsPartialOutputWithoutStoppingDiscovery()
    {
        var warnings = new List<Exception>();
        var entries = ApplicationUninstallerFactory.GetMiscUninstallerEntries(_ => { },
            [new QuerySource(unchecked((int)0x80070005), "Partial"), new QuerySource(0, "Other")], warnings.Add);

        Assert.HasCount(1, warnings);
        Assert.IsInstanceOfType<IOException>(warnings[0]);
        StringAssert.Contains(warnings[0].Message, "StoreAppHelper.exe", StringComparison.Ordinal);
        StringAssert.Contains(warnings[0].Message, "0x80070005", StringComparison.Ordinal);
        Assert.HasCount(1, entries);
        Assert.AreEqual("Other", entries[0].DisplayName);
    }

    private sealed class QuerySource(int exitCode, string output) : IIndependantUninstallerFactory
    {
        public string DisplayName => "Synthetic query";

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback) =>
            [new ApplicationUninstallerEntry { DisplayName = DiscoveryHelper.CheckOutput("StoreAppHelper.exe", exitCode, output) }];
    }
}
