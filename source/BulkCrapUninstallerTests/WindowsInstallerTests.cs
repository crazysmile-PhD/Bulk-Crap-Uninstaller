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

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class WindowsInstallerTests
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
        Assert.IsTrue(MsiPackage.IsCacheFile(@"c:\WINDOWS\Installer\abc.msi", windows));
        foreach (var path in new[] { null, "", "local.msi", @"\\host\Windows\Installer\a.msi",
                     @"C:\Windows\Installer\..\a.msi", @"C:\Windows\InstallerX\a.msi",
                     @"C:\Windows\Installer\a.msi:stream.msi", @"C:\Windows\Installer\a.msp" })
            Assert.IsFalse(MsiPackage.IsCacheFile(path, windows), path);
    }

    [TestMethod]
    public void MsiDoesNotClaimSharedDirectoriesOrTreatAnInferredFolderAsAnInstallation()
    {
        var root = Directory.CreateTempSubdirectory("bcu-component-");
        try
        {
            var first = Path.Combine(root.CreateSubdirectory("First").FullName, "Editor.exe");
            var second = Path.Combine(root.CreateSubdirectory("Second").FullName, "Other.exe");
            var app = new ApplicationUninstallerEntry { DisplayName = "Editor" };
            MsiInfoAdder.ApplyComponents(app, [first, second]);
            Assert.IsNull(app.InstallLocation);
            Assert.IsNull(app.ConfirmedInstallLocation);

            app = new ApplicationUninstallerEntry { DisplayName = "Editor" };
            MsiInfoAdder.ApplyComponents(app, [first]);
            Assert.AreEqual(Path.GetDirectoryName(first), app.InstallLocation);
            Assert.IsNull(app.ConfirmedInstallLocation);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void DirectoryEvidenceSkipsRedundantLookupsButIncludesExecutablesAndRetriesMissingFiles()
    {
        var id = Guid.NewGuid().ToString("B");
        var first = new MsiPackage.Component(Guid.NewGuid().ToString("B"), "Bin", false);
        var second = new MsiPackage.Component(Guid.NewGuid().ToString("B"), "Bin", false);
        var executable = new MsiPackage.Component(Guid.NewGuid().ToString("B"), "Bin", true);
        var data = new MsiPackage.Component(Guid.NewGuid().ToString("B"), "Data", false);
        var calls = 0;
        var fallback = new MsiPackage.Component(Guid.NewGuid().ToString("B"), "Data", false);
        var files = MsiPackage.ResolveFiles(id, [first, second, first, executable, data, fallback, data], (_, component) =>
        {
            calls++;
            Assert.IsTrue(component != first.Id && component != second.Id);
            if (component == executable.Id) return @"C:\Other\editor.exe";
            if (component == fallback.Id) return @"C:\External\data.dat";
            return null;
        }, null, CancellationToken.None);
        Assert.AreEqual(3, calls);
        Assert.HasCount(2, files);
        var owner = new ApplicationUninstallerEntry { IsRegistered = true, UninstallerKind = UninstallerType.Msiexec };
        MsiInfoAdder.ApplyComponents(owner, files);
        var app = new ApplicationUninstallerEntry { InstallLocation = @"C:\External" };
        var sibling = new ApplicationUninstallerEntry { InstallLocation = @"C:\ExternalPlus" };
        Assert.AreSame(sibling, DirectoryFactory.IndependentFolders([app, sibling], [owner]).Single());
    }

    [TestMethod]
    public void LargePackagesKeepOneVerifiedMarkerPerDirectoryAndStopWhenCancelled()
    {
        var product = Guid.NewGuid().ToString("B");
        var dirs = Enumerable.Range(0, 256).Select(_ => Guid.NewGuid().ToString("B")).ToArray();
        var keys = dirs.SelectMany(dir => new[]
        {
            new MsiPackage.Component(Guid.NewGuid().ToString("B"), dir, false),
            new MsiPackage.Component(dir, dir, false),
            new MsiPackage.Component(dir, dir, false)
        }).ToList();
        var valid = dirs.ToHashSet(StringComparer.Ordinal);
        var calls = 0;
        var markers = MsiPackage.ResolveFiles(product, keys, (_, code) =>
        {
            Interlocked.Increment(ref calls);
            return valid.Contains(code) ? $@"C:\Apps\{code}\file.txt" : null;
        }, null, CancellationToken.None);
        Assert.AreEqual(dirs.Length * 2, calls);
        CollectionAssert.AreEqual(dirs.Select(dir => $@"C:\Apps\{dir}\file.txt").ToArray(), markers.ToArray());

        using var stop = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => MsiPackage.ResolveFiles(product, keys, (_, _) =>
        {
            stop.Cancel();
            return null;
        }, null, stop.Token));
    }

    [TestMethod]
    public void ResolvesOnlyValidLocalFilesForTheRequestedProduct()
    {
        var product = Guid.NewGuid().ToString("B");
        var components = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid().ToString("B")).ToArray();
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
                5 => @"C:\Test\data.txt",
                6 => @"C:\Test\data:stream.exe",
                _ => "file.txt"
            };
        }
        var keys = components.Append("bad").Append(Guid.Empty.ToString("B"))
            .Select(id => new MsiPackage.Component(id, "App", true));
        var files = MsiPackage.ResolveFiles(product, keys,
            GetPath, null, CancellationToken.None);
        Assert.AreEqual(7, calls);
        Assert.AreEqual(@"C:\Test\tool.exe", files.Single());
        var stopped = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => MsiPackage.ResolveFiles(product, keys, GetPath, null, stopped));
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
