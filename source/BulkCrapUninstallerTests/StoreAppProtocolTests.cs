using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StoreAppHelper;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class StoreAppProtocolTests
    {
        private static readonly string[] QueryArguments = { "/query" };

        [TestMethod]
        public void PowerShellCommandQuotesTheEntirePackageName()
        {
            Assert.AreEqual("Remove-AppxPackage -package 'Example_1.0_x64__abc' -confirm:$false",
                StoreAppFactory.GetPowerShellRemoveCommand("Example_1.0_x64__abc"));
            Assert.AreEqual("Remove-AppxPackage -package 'Vendor''; Remove-Item C:\\tmp; #_1' -confirm:$false",
                StoreAppFactory.GetPowerShellRemoveCommand("Vendor'; Remove-Item C:\\tmp; #_1"));
            foreach (var quote in "\u2018\u2019\u201A\u201B")
            {
                var name = $"Vendor{quote}; Write-Output injected; #";
                var expected = $"Remove-AppxPackage -package 'Vendor{quote}{quote}; Write-Output injected; #' -confirm:$false";
                Assert.AreEqual(expected, StoreAppFactory.GetPowerShellRemoveCommand(name));
            }
            Assert.Throws<ArgumentNullException>(() => StoreAppFactory.GetPowerShellRemoveCommand(null!));
            Assert.Throws<ArgumentException>(() => StoreAppFactory.GetPowerShellRemoveCommand(" \t\r\n"));
        }

        [TestMethod]
        public void QueryOutputRoundTripsMultipleAppsThroughFactoryParser()
        {
            var apps = new[]
            {
                new App("first_1.0_x64__id", "First: app\r\nname", "First publisher", null, @"C:\Apps\First", true),
                new App("second_2.0_x64__id", "Second", "Second: publisher", @"D:\Apps\Second\Logo.png", @"D:\Apps\Second", false)
            };
            using var output = new StringWriter();
            var result = StoreAppHelper.Program.Run(QueryArguments, () => apps,
                _ => throw new AssertFailedException("Query must not uninstall"), output,
                ex => throw new AssertFailedException("Query unexpectedly logged: " + ex));
            var records = FactoryTools.ExtractAppDataSetsFromHelperOutput(output.ToString()).ToArray();

            Assert.AreEqual(0, result);
            Assert.AreEqual(2, records.Length);
            Assert.AreEqual(apps[0].FullName, records[0]["FullName"]);
            Assert.AreEqual("First: app name", records[0]["DisplayName"]);
            Assert.AreEqual("First publisher", records[0]["PublisherDisplayName"]);
            Assert.AreEqual(string.Empty, records[0]["Logo"]);
            Assert.AreEqual(apps[0].InstalledLocation, records[0]["InstalledLocation"]);
            Assert.AreEqual("True", records[0]["IsProtected"]);
            Assert.AreEqual(apps[1].FullName, records[1]["FullName"]);
            Assert.AreEqual(apps[1].DisplayName, records[1]["DisplayName"]);
            Assert.AreEqual(apps[1].PublisherDisplayName, records[1]["PublisherDisplayName"]);
            Assert.AreEqual(apps[1].Logo, records[1]["Logo"]);
            Assert.AreEqual(apps[1].InstalledLocation, records[1]["InstalledLocation"]);
            Assert.AreEqual("False", records[1]["IsProtected"]);
        }
    }
}
