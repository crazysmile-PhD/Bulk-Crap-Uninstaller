#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Bcu.Packaging;
using Klocman;
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Uninstaller;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

// Invoked explicitly on a disposable GitHub-hosted Windows runner, outside VSTest.
// Never accept a command line, package path or a product chosen by discovery.
internal static class InstallerProbe
{
    private static bool IsDisposableRunner => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
        Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted";

    internal static int Run()
    {
        if (!IsDisposableRunner) return 2;

        var id = Guid.NewGuid();
        var directory = Directory.CreateTempSubdirectory("bcu-installer-");
        var package = Path.Combine(directory.FullName, "test.msi");
        var installed = false;
        try
        {
            CreatePackage(package, id);
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                ArgumentList = { "/i", package, "/qn", "/norestart" }
            };
            using var process = Process.Start(start) ?? throw new IOException("Could not launch the MSI fixture.");
            process.WaitForExit();
            if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
            installed = true;
            Verify(id, directory.FullName);
            installed = false;
            return 0;
        }
        finally
        {
            if (installed && !MsiProduct.IsMissing(id))
            {
                using var cleanup = Process.Start(MsiProduct.CreateCommand(id, modify: false, quiet: true));
                cleanup?.WaitForExit();
            }
            directory.Delete(true);
        }
    }

    private static void Verify(Guid id, string desktop)
    {
        var name = $"BCU-Fixture-{id:N}";
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name, "proof.txt");
        var product = new MsiProduct(id);
        if (!product.IsInstalled || !MsiProduct.EnumerateProducts(CancellationToken.None).Contains(id) ||
            product.GetProperty("InstalledProductName") != name || product.GetProperty("VersionString") != "1.2.3" ||
            !File.Exists(file) || File.ReadAllText(file) != id.ToString("D"))
            throw new InvalidDataException("The synthetic MSI identity or payload did not match.");
        var exe = Path.ChangeExtension(file, ".exe");
        if (!File.Exists(exe) || File.ReadAllText(exe) != id.ToString("D"))
            throw new InvalidDataException("The synthetic MSI executable marker did not match.");
        var folder = Path.GetDirectoryName(file)!;
        if (!InstallerFolders.Contains(folder) || FolderRemoval.IsCandidate(folder))
            throw new InvalidDataException("An active Installer directory was not protected.");
        var shortcut = Path.Combine(folder, "BCU Proof.lnk");
        if (!File.Exists(shortcut)) throw new FileNotFoundException("Missing advertised shortcut.", shortcut);
        var workerProduct = MsiProduct.ShortcutProduct(shortcut);
        var uiProduct = Guid.Empty;
        var sta = new Thread(() =>
        {
            _ = System.Windows.Forms.Application.OleRequired();
            uiProduct = MsiProduct.ShortcutProduct(shortcut);
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        if (workerProduct != id || uiProduct != id)
            throw new InvalidDataException($"Expected {id:B}, worker returned {workerProduct:B}, STA returned {uiProduct:B}.");
        var copy = Path.Combine(desktop, name + ".lnk");
        File.Copy(shortcut, copy);

        var entry = ReadRegistration(id);
        if (!entry.IsRegistered || entry.DisplayName != name || entry.BundleProviderKey != id ||
            !entry.CanGenerateMsiCommand || entry.ConfirmedInstallLocation != null)
            throw new InvalidDataException("The synthetic MSI registration did not identify the expected product.");
        var links = new TargetedReferences([], [], [desktop]);
        links.Setup([entry]);
        links.CaptureInstallerLinks(entry);
        var policy = new RemovalPolicy([entry], []);
        if (policy.Allows(links.FindJunk(entry).Single()))
            throw new InvalidDataException("An active product's shortcut was offered for cleanup.");
        using var removal = entry.RunUninstaller(silentIfAvailable: true, simulate: false)
            ?? throw new IOException("The normal uninstall path did not start the MSI fixture.");
        removal.WaitForExit();
        var exit = removal.ExitCode;
        if (exit != 0 || !entry.IsRegistryKeyDefinitelyMissing() || !MsiProduct.IsMissing(id) || File.Exists(file) || File.Exists(exe) || File.Exists(shortcut) ||
            MsiProduct.EnumerateProducts(CancellationToken.None).Contains(id))
            throw new InvalidOperationException($"The MSI fixture was not completely removed (exit {exit}).");
        if (links.FindJunk(entry).SingleOrDefault() is not FileSystemJunk { Source: ShortcutTarget evidence } remaining ||
            !policy.Allows(remaining))
            throw new InvalidDataException("The unchanged copy was not recognized after the product was removed.");
        evidence.Verify(remaining);
        File.AppendAllText(copy, "changed");
        if (links.FindJunk(entry).Any()) throw new InvalidDataException("A changed link retained its previous owner.");
        try
        {
            evidence.Verify(remaining);
            throw new InvalidOperationException("The stale link passed the final check.");
        }
        catch (IOException) { /* A changed link must be rejected. */ }
        Console.WriteLine($"Verified protected folder and advertised shortcut for {id:B} before and after uninstall.");
    }

    private static ApplicationUninstallerEntry ReadRegistration(Guid id)
    {
        var factory = new RegistryFactory([id]);
        foreach (var root in RegistryFactory.GetUninstallRoots())
        {
            using var key = root.Hive.OpenSubKey($@"{root.Path}\{id:B}");
            if (key != null && factory.TryCreateFromRegistry(key, root.Is64Bit) is { } app) return app;
        }
        throw new InvalidDataException("Windows did not publish the test product's uninstall registration.");
    }

    // Only on disposable runners, simulate another version of this product
    // with two small markers. Neither fixture can uninstall another product.
    internal static int RelatedPackage(bool newer)
    {
        if (!IsDisposableRunner) return 2;
        var id = Guid.NewGuid();
        var directory = Directory.CreateTempSubdirectory("bcu-upgrade-");
        var path = Path.Combine(directory.FullName, $"{id:B}.msi");
        CreatePackage(path, id, newer ? "255.255.65535" : "1.0.0");
        Console.WriteLine(path);
        return 0;
    }

    private static void CreatePackage(string path, Guid id, string? relatedVersion = null)
    {
        var source = Path.GetDirectoryName(path)!;
        File.WriteAllText(Path.Combine(source, "proof.txt"), id.ToString("D"));
        // Target of the advertised shortcut. The marker is never executed.
        File.WriteAllText(Path.Combine(source, "proof.exe"), id.ToString("D"));
        var name = $"BCU-Fixture-{id:N}";
        using var package = new InstallerDatabase(path);
        package.Initialize(name, "BCU Tests", relatedVersion ?? "1.2.3", id, RuntimeInformation.ProcessArchitecture, compressed: false);
        var root = "LocalAppDataFolder";
        if (relatedVersion != null)
        {
            package.Property("ALLUSERS", "1");
            package.Property("UpgradeCode", PackageLayout.Family);
            root = "ProgramFiles64Folder";
        }
        package.Directory(root, "TARGETDIR", ".");
        package.Directory("INSTALLDIR", root, $"BCUTEST|{name}:.");
        package.File("Proof", "INSTALLDIR", Guid.NewGuid(), "proof.txt", 36, 1, compressed: false);
        package.File("Exe", "INSTALLDIR", Guid.NewGuid(), "proof.exe", 36, 2, compressed: false);
        package.Add("Media", "DiskId,LastSequence", 1, 2);
        package.Add("Shortcut", "Shortcut,Directory_,Name,Component_,Target", "Marker", "INSTALLDIR", "BCUPROOF|BCU Proof", "Exe", "Main");
        package.Commit();
    }
}
