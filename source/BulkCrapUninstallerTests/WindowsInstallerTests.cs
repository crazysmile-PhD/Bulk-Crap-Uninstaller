#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman.WindowsInstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class WindowsInstallerTests
{
    [TestMethod]
    public void RegistryPackingIsReversibleAndMatchesInstallerFormat()
    {
        var id = new Guid("12345678-9abc-def0-1234-56789abcdef0");
        var packed = MsiProduct.PackGuid(id);
        Assert.AreEqual("87654321cba90fed21436587a9cbed0f", packed.ToString("N"));
        Assert.AreEqual(id, MsiProduct.PackGuid(packed));
    }

    [TestMethod]
    public void MissingMetadataUsesOnlyNecessaryQueriesOncePerScan()
    {
        var calls = new List<string>();
        var id = Guid.NewGuid();
        string? Read(string code, string name)
        {
            Assert.AreEqual(id.ToString("B").ToUpperInvariant(), code);
            calls.Add(name);
            return name switch
            {
                "InstalledProductName" => "Installed name",
                "VersionString" => "1, 2, 3",
                "InstallDate" => "20240229",
                "URLInfoAbout" => "https://example.org/",
                "Publisher" or "Version" or "ProductName" => throw new AssertFailedException(name),
                _ => null
            };
        }

        var entry = new ApplicationUninstallerEntry { Publisher = "Keep this" };
        var product = new MsiProduct(id, Read);
        MsiInfoAdder.ApplyProperties(entry, product);
        var first = calls.Count;
        MsiInfoAdder.ApplyProperties(entry, product);
        Assert.AreEqual(first, calls.Count);
        Assert.AreEqual(first, calls.Distinct().Count());
        Assert.AreEqual("Installed name", entry.DisplayName);
        Assert.AreEqual("Keep this", entry.Publisher);
        Assert.AreEqual("1.2.3", entry.DisplayVersion);
        Assert.AreEqual(new DateTime(2024, 2, 29), entry.InstallDate);
        Assert.AreEqual("https://example.org/", entry.AboutUrl);
        Assert.IsNull(new MsiProduct(id, Read).GetProperty("ProductIcon"));
        Assert.AreEqual(first + 1, calls.Count);
    }

    [TestMethod]
    public void InvalidDatesAndEmptyMetadataDoNotDamageExistingValues()
    {
        var entry = new ApplicationUninstallerEntry { DisplayName = "Original" };
        MsiInfoAdder.ApplyProperties(entry, new MsiProduct(Guid.NewGuid(), (_, key) => key switch
        {
            "InstallDate" => "20230229",
            "Version" => "42",
            _ => null
        }));
        Assert.AreEqual(default, entry.InstallDate);
        Assert.AreEqual("Original", entry.DisplayName);
        Assert.AreEqual("42", entry.DisplayVersion);
    }

    [TestMethod]
    public void OnlyDirectInstallerCacheFilesMayBeOpened()
    {
        const string windows = @"C:\Windows";
        Assert.IsTrue(MsiPackage.IsCacheFile(@"c:\WINDOWS\Installer\abc.msi", windows));
        foreach (var path in new[] { null, "", "local.msi", @"\\host\Windows\Installer\a.msi",
                     @"C:\Windows\Installer\..\a.msi", @"C:\Windows\InstallerX\a.msi",
                     @"C:\Windows\Installer\a.msi:stream.msi", @"C:\Windows\Installer\a.msp" })
            Assert.IsFalse(MsiPackage.IsCacheFile(path, windows), path);
    }

    [TestMethod]
    public void ResolvesOnlyValidLocalFilesForTheRequestedProduct()
    {
        var product = Guid.NewGuid().ToString("B");
        var components = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid().ToString("B")).ToArray();
        var calls = 0;
        string GetPath(string code, string component)
        {
            Assert.AreEqual(product, code);
            Assert.AreEqual(components[calls++], component);
            return calls switch
            {
                1 => @"C:\Test\tool.exe",
                2 => @"c:\test\TOOL.exe",
                3 => @"02:\Software\Example",
                4 => @"\\host\store\tool.exe",
                _ => "file.txt"
            };
        }
        var files = MsiPackage.ResolveFiles(product, components.Append("bad").Append(Guid.Empty.ToString("B")),
            GetPath, CancellationToken.None);
        Assert.AreEqual(5, calls);
        Assert.AreEqual(@"C:\Test\tool.exe", files.Single());
        var stopped = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => MsiPackage.ResolveFiles(product, components, GetPath, stopped));
        Assert.Throws<OperationCanceledException>(() => MsiProduct.EnumerateProducts(stopped).First());
    }

    [TestMethod]
    public void MsiCommandsUseTheSystemBinaryAndAnExactProductCode()
    {
        var id = Guid.NewGuid();
        var request = MsiProduct.CreateCommand(id, modify: false, quiet: true);
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), request.FileName);
        Assert.IsFalse(request.UseShellExecute);
        CollectionAssert.AreEqual(new[] { "/qb", $"/X{id:B}", "REBOOT=ReallySuppress", "/norestart" }, request.ArgumentList);
        Assert.AreEqual($"/I{id:B}", MsiProduct.CreateCommand(id, modify: true, quiet: false).ArgumentList.Single());
        Assert.Throws<ArgumentException>(() => MsiProduct.CreateCommand(Guid.Empty, false, false));
        Assert.Throws<ArgumentException>(() => MsiProduct.CreateCommand(id, true, true));
    }
}
