using System;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class InstallerIdentityTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-installer-id-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static ApplicationUninstallerEntry ReadProduct(string path)
    {
        var metadata = FileVersionInfo.GetVersionInfo(path);
        Assert.IsFalse(string.IsNullOrWhiteSpace(metadata.ProductName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(metadata.CompanyName));
        return new ApplicationUninstallerEntry { DisplayName = metadata.ProductName, Publisher = metadata.CompanyName };
    }

    [TestMethod]
    [DataRow("setup.exe")]
    [DataRow("INSTALLER.EXE")]
    public void RequiresBothExactProductAndPublisher(string name)
    {
        var path = Path.Combine(_root.FullName, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe"), path);
        var app = ReadProduct(path);
        var product = app.DisplayName;
        var publisher = app.Publisher;
        Assert.IsTrue(InstallerIdentity.Matches(path, app));
        app.DisplayName = product.ToUpperInvariant() + " 1.2.3";
        Assert.IsTrue(InstallerIdentity.Matches(path, app));
        app.DisplayName = product + " Pro";
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
        app.DisplayName = product;
        app.Publisher = publisher + " Inc.";
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
        app.Publisher = null;
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
        app.Publisher = publisher;
        app.DisplayName = null;
        app.RegistryKeyName = product;
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
    }

    [TestMethod]
    public void RejectsUnexpectedNamesMissingFilesInvalidImagesAndRenamedLibraries()
    {
        var original = Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe");
        var app = ReadProduct(original);
        Assert.IsFalse(InstallerIdentity.Matches(original, app));
        var path = Path.Combine(_root.FullName, "installer.exe");
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
        File.WriteAllText(path, "MZ " + app.DisplayName + " " + app.Publisher);
        Assert.IsFalse(InstallerIdentity.Matches(path, app));
        File.Copy(typeof(ApplicationUninstallerEntry).Assembly.Location, path, true);
        Assert.IsFalse(InstallerIdentity.Matches(path, ReadProduct(path)));
    }
}
