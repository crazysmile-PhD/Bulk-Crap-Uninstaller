using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DiscoveryBoundaryTests
{
    private const string Choco = @"C:\Fake Tools\choco.exe";

    [TestMethod]
    public void ExcludingAnInstalledDirectoryPreservesSiblingApplicationsAtBothDepths()
    {
        var root = Directory.CreateTempSubdirectory("bcu-inventory-");
        try
        {
            var installed = root.CreateSubdirectory("Foo");
            var child = installed.CreateSubdirectory("Child");
            var sibling = root.CreateSubdirectory("FooBar");
            foreach (var directory in new[] { installed, child, sibling })
                File.WriteAllText(Path.Combine(directory.FullName, "Example.exe"), "fixture");

            string[] exclusions = [installed.FullName];
            Assert.AreEqual(sibling.FullName, DirectoryFactory.ScanDirectory(sibling, exclusions).Single().InstallLocation);
            Assert.AreEqual(sibling.FullName, DirectoryFactory.ScanDirectory(root, exclusions).Single().InstallLocation);
            Assert.HasCount(0, DirectoryFactory.ScanDirectory(child, exclusions));
            Assert.HasCount(0, DirectoryFactory.ScanDirectory(installed, [installed.FullName.ToUpperInvariant().Replace('\\', '/') + "/"]));
            Assert.HasCount(1, DirectoryFactory.ScanDirectory(sibling, ["Foo", "FooBar"]));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  \r\n")]
    [DataRow("Chocolatey v2.0.0\r\n0 packages installed.\r\n")]
    public void EmptyChocolateyListsAreValid(string output)
    {
        Assert.HasCount(0, ChocolateyFactory.ParsePackages(Choco, output));
    }

    [TestMethod]
    [DataRow("Chocolatey v2.0.0\r\none.install 1.2.3\r\n Title: Product")]
    [DataRow("one.install 1.2.3\n Title: Product\n1 package installed.\n")]
    public void ChocolateyAcceptsASinglePackageWithOrWithoutAFooter(string output)
    {
        var entry = ChocolateyFactory.ParsePackages(Choco, output).Single();
        Assert.AreEqual("Choco one.install", entry.RatingId);
        Assert.AreEqual("Product", entry.DisplayName);
        StringAssert.Contains(entry.UninstallString, "uninstall one.install -y -r", StringComparison.Ordinal);
        Assert.HasCount(1, entry.AdditionalJunk);
    }

    [TestMethod]
    public void ChocolateyKeepsTheLastPackageAndSeparatesMetadata()
    {
        var entries = ChocolateyFactory.ParsePackages(Choco,
            "Chocolatey v2.0.0\r\nfirst 1.0\r\n Title: First | Published: today\r\n Summary: A\r\n" +
            "last-tool 2.0\r\n Title: Last\r\n Summary: B\r\n2 packages installed.");
        Assert.HasCount(2, entries);
        Assert.AreEqual("A", entries[0].Comment);
        Assert.AreEqual("B", entries[1].Comment);
        Assert.AreEqual("Choco last-tool", entries[1].RatingId);
    }

    [TestMethod]
    public void ChocolateyUsesThePackageIdWhenTheTitleIsEmpty()
    {
        var entry = ChocolateyFactory.ParsePackages(Choco, "one 1.0\n Title: ").Single();
        Assert.AreEqual("one", entry.DisplayName);
    }

    [TestMethod]
    public void ChocolateyReportsIncompleteListsWhenTheCountDisagrees()
    {
        Assert.Throws<InvalidDataException>(() =>
            ChocolateyFactory.ParsePackages(Choco, "first 1.0\n Title: First\n2 packages installed."));
    }
}
