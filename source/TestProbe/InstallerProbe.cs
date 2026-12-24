#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Uninstaller;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders;

namespace BulkCrapUninstallerTests;

// Invoked explicitly on a disposable GitHub-hosted Windows runner, outside VSTest.
// Never accept a command line, package path or a product chosen by discovery.
internal static class InstallerProbe
{
    internal static int Run()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;

        var id = Guid.NewGuid();
        var directory = Directory.CreateTempSubdirectory("bcu-installer-");
        var package = Path.Combine(directory.FullName, "test.msi");
        var installed = false;
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "proof.txt"), id.ToString("D"));
            // Target of the advertised shortcut. Never execute it.
            File.WriteAllText(Path.Combine(directory.FullName, "proof.exe"), id.ToString("D"));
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
        var original = File.ReadAllBytes(copy);

        var entry = ReadRegistration(id);
        if (!entry.IsRegistered || entry.DisplayName != name || entry.BundleProviderKey != id ||
            !entry.CanGenerateMsiCommand || entry.ConfirmedInstallLocation != null)
            throw new InvalidDataException("The synthetic MSI registration did not identify the expected product.");
        var links = new TargetedReferences([], [], [desktop]);
        links.Setup([entry]);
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
        if (!File.Exists(copy)) throw new InvalidDataException("Windows removed the copied shortcut.");
        if (!File.ReadAllBytes(copy).AsSpan().SequenceEqual(original))
            throw new InvalidDataException("Windows rewrote the copied shortcut.");
        var remaining = links.FindJunk(entry).SingleOrDefault();
        if (remaining == null || !policy.Allows(remaining))
        {
            var result = -1;
            var linked = string.Empty;
            var reader = new Thread(() =>
            {
                _ = System.Windows.Forms.Application.OleRequired();
                Span<char> buffer = stackalloc char[39];
                buffer.Clear();
                result = Klocman.WindowsInstaller.NativeMethods.GetShortcutTarget(copy, buffer, 0, 0);
                linked = buffer[..38].TrimEnd('\0').ToString();
            });
            reader.SetApartmentState(ApartmentState.STA);
            reader.Start();
            reader.Join();
            throw new InvalidDataException($"Expected {id:B}. Link present: {remaining != null}, worker: {MsiProduct.ShortcutProduct(copy):B}, STA: {result} {linked}.");
        }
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

    // MSI write APIs belong only to this fixture. No custom action or elevated installation.
    private static void CreatePackage(string path, Guid id)
    {
        var name = $"BCU-Fixture-{id:N}";
        var code = id.ToString("B").ToUpperInvariant();
        var component = Guid.NewGuid().ToString("B").ToUpperInvariant();
        var statements = $"""
            CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL PRIMARY KEY `Property`)
            INSERT INTO `Property` (`Property`,`Value`) VALUES ('ProductCode','{code}')
            INSERT INTO `Property` (`Property`,`Value`) VALUES ('ProductName','{name}')
            INSERT INTO `Property` (`Property`,`Value`) VALUES ('ProductVersion','1.2.3')
            INSERT INTO `Property` (`Property`,`Value`) VALUES ('ProductLanguage','1033')
            INSERT INTO `Property` (`Property`,`Value`) VALUES ('Manufacturer','BCU Tests')
            CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL PRIMARY KEY `Directory`)
            INSERT INTO `Directory` (`Directory`,`DefaultDir`) VALUES ('TARGETDIR','SourceDir')
            INSERT INTO `Directory` (`Directory`,`Directory_Parent`,`DefaultDir`) VALUES ('LocalAppDataFolder','TARGETDIR','.')
            INSERT INTO `Directory` (`Directory`,`Directory_Parent`,`DefaultDir`) VALUES ('INSTALLDIR','LocalAppDataFolder','BCUTEST|{name}:.')
            CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64), `Description` CHAR(255), `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)
            INSERT INTO `Feature` (`Feature`,`Level`,`Attributes`) VALUES ('Main',1,0)
            CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)
            INSERT INTO `Component` (`Component`,`ComponentId`,`Directory_`,`Attributes`,`KeyPath`) VALUES ('TestFile','{component}','INSTALLDIR',0,'Proof')
            INSERT INTO `Component` (`Component`,`ComponentId`,`Directory_`,`Attributes`,`KeyPath`) VALUES ('TestExe','{Guid.NewGuid().ToString("B").ToUpperInvariant()}','INSTALLDIR',0,'Exe')
            CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`,`Component_`)
            INSERT INTO `FeatureComponents` (`Feature_`,`Component_`) VALUES ('Main','TestFile')
            INSERT INTO `FeatureComponents` (`Feature_`,`Component_`) VALUES ('Main','TestExe')
            CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)
            INSERT INTO `File` (`File`,`Component_`,`FileName`,`FileSize`,`Attributes`,`Sequence`) VALUES ('Proof','TestFile','proof.txt',36,8192,1)
            INSERT INTO `File` (`File`,`Component_`,`FileName`,`FileSize`,`Attributes`,`Sequence`) VALUES ('Exe','TestExe','proof.exe',36,8192,2)
            CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64), `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)
            INSERT INTO `Media` (`DiskId`,`LastSequence`) VALUES (1,2)
            CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255), `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)
            INSERT INTO `Shortcut` (`Shortcut`,`Directory_`,`Name`,`Component_`,`Target`) VALUES ('Marker','INSTALLDIR','BCUPROOF|BCU Proof','TestExe','Main')
            CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('CostInitialize',800)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('FileCost',900)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('CostFinalize',1000)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('InstallValidate',1400)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('InstallInitialize',1500)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('ProcessComponents',1600)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('UnpublishFeatures',1800)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('RemoveShortcuts',3200)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('RemoveFiles',3500)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('InstallFiles',4000)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('CreateShortcuts',4500)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('RegisterProduct',6100)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('PublishFeatures',6300)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('PublishProduct',6400)
            INSERT INTO `InstallExecuteSequence` (`Action`,`Sequence`) VALUES ('InstallFinalize',6600)
            """;

        const int create = 3;
        Check(MsiOpenDatabaseW(path, create, out var database));
        try
        {
            Check(MsiGetSummaryInformationW(database, 0, 7, out var summary));
            try
            {
                SetText(summary, 2, "Installation Database");
                SetText(summary, 3, name);
                SetText(summary, 4, "BCU Tests");
                SetText(summary, 7, "Intel;1033");
                SetText(summary, 9, Guid.NewGuid().ToString("B").ToUpperInvariant());
                Check(MsiSummaryInfoSetPropertyW(summary, 14, 3, 200, 0, null));
                Check(MsiSummaryInfoSetPropertyW(summary, 15, 3, 0, 0, null));
                Check(MsiSummaryInfoPersist(summary));
            }
            finally { _ = MsiCloseHandle(summary); }

            foreach (var statement in statements.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Check(MsiDatabaseOpenViewW(database, statement, out var view), statement);
                try { Check(MsiViewExecute(view, 0), statement); }
                finally { _ = MsiCloseHandle(view); }
            }
            Check(MsiDatabaseCommit(database));
        }
        finally { _ = MsiCloseHandle(database); }
    }

    private static void SetText(uint summary, int field, string value) =>
        Check(MsiSummaryInfoSetPropertyW(summary, field, 30, 0, 0, value));

    private static void Check(int result, string context = "Creating the MSI test database")
    {
        if (result != 0) throw new Win32Exception(result, $"{context} failed with MSI code {result}.");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MsiOpenDatabaseW(string path, nint mode, out uint database);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MsiDatabaseOpenViewW(uint database, string query, out uint view);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern int MsiViewExecute(uint view, uint record);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern int MsiCloseHandle(uint handle);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern int MsiGetSummaryInformationW(uint database, nint path, int updates, out uint summary);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MsiSummaryInfoSetPropertyW(uint summary, int field, int type, int number, nint time, string? value);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern int MsiSummaryInfoPersist(uint summary);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern int MsiDatabaseCommit(uint database);
}
