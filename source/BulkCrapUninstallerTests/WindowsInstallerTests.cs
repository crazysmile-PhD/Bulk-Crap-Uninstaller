#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman.WindowsInstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class WindowsInstallerTests
{
    [TestMethod]
    public void AdvertisedLinksMatchOnlyTheRegisteredProductWithoutRequiringAnInstallFolder()
    {
        var id = Guid.NewGuid();
        var owner = new ApplicationUninstallerEntry
        {
            BundleProviderKey = id, UninstallerKind = UninstallerType.Msiexec, IsRegistered = true
        };
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var link = Path.Combine(directory.FullName, "Editor.lnk");
            File.WriteAllText(link, "inert");
            var evidence = new ShortcutTarget(link, string.Empty, id);
            var item = new FileSystemJunk(new FileInfo(link), owner, evidence);
            Assert.IsNull(owner.ConfirmedInstallLocation);
            Assert.IsTrue(evidence.Describes(item));
            owner.BundleProviderKey = Guid.NewGuid();
            Assert.IsFalse(evidence.Describes(item));
            owner.BundleProviderKey = id;
            owner.IsRegistered = false;
            Assert.IsFalse(evidence.Describes(item));
            owner.IsRegistered = true;
            owner.UninstallerKind = UninstallerType.Unknown;
            Assert.IsFalse(evidence.Describes(item));
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void InstallerShortcutLookupIgnoresOtherPaths()
    {
        foreach (var path in new[] { "relative.lnk", @"\\share\apps\app.lnk", @"C:\app.exe", @"C:\folder.lnk\app.zip" })
            Assert.AreEqual(Guid.Empty, MsiProduct.ShortcutProduct(path));
    }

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
        Assert.AreEqual("https://example.org/", entry.WebsiteText);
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
        Assert.IsTrue(MsiProduct.IsCacheFile(@"c:\WINDOWS\Installer\abc.msi", windows));
        foreach (var path in new[] { null, "", "local.msi", @"\\host\Windows\Installer\a.msi",
                     @"C:\Windows\Installer\..\a.msi", @"C:\Windows\InstallerX\a.msi",
                     @"C:\Windows\Installer\a.msi:stream.msi", @"C:\Windows\Installer\a.msp" })
            Assert.IsFalse(MsiProduct.IsCacheFile(path, windows), path);
    }

    [TestMethod]
    public void MissingLocationDoesNotTriggerPackageOrComponentDiscovery()
    {
        var app = new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Msiexec };
        var product = new MsiProduct(Guid.NewGuid(), (_, key) => key == "LocalPackage"
            ? throw new AssertFailedException("The cached installer is not inventory data.") : null);
        MsiInfoAdder.ApplyProperties(app, product);
        Assert.IsNull(app.InstallLocation);
        Assert.IsNull(app.SortedExecutables);
        Assert.IsNull(app.UninstallerFullFilename);
    }

    [TestMethod]
    public void CancelledEnumerationDoesNotCallWindowsInstaller()
    {
        var stopped = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => MsiProduct.EnumerateProducts(stopped).First());
    }

    [TestMethod]
    [DataRow("MsiExec.exe /I{12345678-9abc-def0-1234-56789abcdef0}")]
    [DataRow("msiexec /x {12345678-9abc-def0-1234-56789abcdef0}")]
    [DataRow("\"%SystemRoot%\\System32\\msiexec.exe\" /uninstall \"{12345678-9abc-def0-1234-56789abcdef0}\"")]
    public void NormalAndQuietMsiUninstallUseTheSelectedProduct(string command)
    {
        var id = new Guid("12345678-9abc-def0-1234-56789abcdef0");
        var entry = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Msiexec, BundleProviderKey = id, UninstallString = command
        };
        foreach (var quiet in new[] { false, true })
        {
            var start = UninstallManager.CreateStartInfo(entry, quiet, "unused");
            Assert.IsFalse(start.UseShellExecute);
            Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), start.FileName);
            Assert.AreEqual(string.Empty, start.Arguments);
            Assert.IsTrue(start.ArgumentList.Contains($"/X{id:B}"));
            Assert.AreEqual(quiet, start.ArgumentList.Contains("/norestart"));
        }
        new MsiUninstallStringGenerator().AddMissingInformation(entry);
        Assert.IsTrue(MsiCommand.Targets(entry.QuietUninstallString, id));
        Assert.IsTrue(UninstallManager.CreateStartInfo(entry, true, "unused").ArgumentList.Contains("/norestart"));
    }

    [TestMethod]
    [DataRow(@"C:\ProgramData\Package Cache\{12345678-9abc-def0-1234-56789abcdef0}\setup.exe /uninstall")]
    [DataRow(@"C:\Apps\remove.exe --engine msiexec.exe")]
    [DataRow(@"C:\Apps\mymsiexec.exe /x")]
    [DataRow(@"C:\Other\msiexec.exe /x {12345678-9abc-def0-1234-56789abcdef0}")]
    [DataRow(@"C:\Apps\installer.msi")]
    public void VendorNamesArgumentsAndPackagesDoNotIdentifyMsiProducts(string value)
    {
        Assert.IsFalse(MsiCommand.IsHost(value));
        Assert.AreNotEqual(UninstallerType.Msiexec, UninstallerTypeAdder.GetUninstallerType(value));
    }

    [TestMethod]
    [DataRow("msiexec.exe /x {aaaaaaaa-1111-1111-1111-111111111111}")]
    [DataRow("msiexec.exe /x {12345678-9abc-def0-1234-56789abcdef0} /x {aaaaaaaa-1111-1111-1111-111111111111}")]
    [DataRow("msiexec.exe /i package.msi")]
    [DataRow("msiexec.exe /x {12345678-9abc-def0-1234-56789abcdef0} CUSTOM_ACTION=1")]
    [DataRow(@"C:\Other\msiexec.exe /x {12345678-9abc-def0-1234-56789abcdef0}")]
    [DataRow(@"C:\Apps\setup.msi")]
    [DataRow("\"C:\\broken.exe /x")]
    public void AmbiguousTargetsNeverFallBackToTheShell(string command)
    {
        var entry = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Msiexec,
            BundleProviderKey = new Guid("12345678-9abc-def0-1234-56789abcdef0"),
            UninstallString = command
        };
        Assert.IsFalse(entry.QuietUninstallPossible);
        new MsiUninstallStringGenerator().AddMissingInformation(entry);
        Assert.IsNull(entry.QuietUninstallString);
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(entry, true, "unused"));
    }

    [TestMethod]
    public void AQuietCommandCannotRedirectToAnotherMsiProduct()
    {
        var id = Guid.NewGuid();
        var entry = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Msiexec, BundleProviderKey = id,
            UninstallString = $"msiexec.exe /I{id:B}", QuietUninstallString = $"msiexec.exe /X{Guid.NewGuid():B} /qn"
        };
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(entry, true, "unused"));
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
