using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DiscoveryBoundaryTests
{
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
}
