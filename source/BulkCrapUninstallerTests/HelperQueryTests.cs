using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class HelperQueryTests
{
    [TestMethod]
    public void SuccessfulQueriesPreserveEmptyAndNonemptyOutput()
    {
        Assert.AreEqual(string.Empty, FactoryTools.CheckHelperOutput("StoreAppHelper.exe", 0, string.Empty));
        const string output = "Name: 測試\r\n\r\n";
        Assert.AreEqual(output, FactoryTools.CheckHelperOutput("OculusHelper.exe", 0, output));
    }

    [TestMethod]
    public void MissingSteamIsOptionalOnlyDuringLocationProbe()
    {
        const int failure = 59;
        Assert.IsNull(FactoryTools.CheckHelperOutput("SteamHelper.exe", failure, "ignored", optionalProbe: true));
        Assert.Throws<IOException>(() => FactoryTools.CheckHelperOutput("SteamHelper.exe", failure, string.Empty));
        const string directory = @"C:\Games\Steam";
        Assert.AreEqual(directory, FactoryTools.CheckHelperOutput("SteamHelper.exe", 0, directory, optionalProbe: true));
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
            [new ApplicationUninstallerEntry { DisplayName = FactoryTools.CheckHelperOutput("StoreAppHelper.exe", exitCode, output) }];
    }
}
