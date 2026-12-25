#nullable enable
using System;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RemovalPolicyTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-policy-");
    private readonly string _name = "BCU-isolated-test-" + Guid.NewGuid().ToString("N");
    private const string Parent = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private string Subkey => Parent + "\\" + _name;

    [TestCleanup]
    public void Cleanup()
    {
        _root.Delete(true);
        Registry.CurrentUser.DeleteSubKeyTree(Subkey, false);
    }

    private ApplicationUninstallerEntry CreateRegistration()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Subkey);
        key.SetValue("DisplayName", _name);
        return new RegistryFactory([]).TryCreateFromRegistry(key, true) ?? throw new AssertFailedException();
    }

    [TestMethod]
    public void RenamingARegistrationDoesNotWriteToItsReplacement()
    {
        var app = CreateRegistration();
        using var key = Registry.CurrentUser.OpenSubKey(Subkey, true)!;
        key.SetValue("UninstallString", @"C:\NewProgram\tool.exe");
        Assert.IsFalse(app.Rename("Should not be written"));
        Assert.AreEqual(_name, key.GetValue("DisplayName"));
        Assert.Throws<IOException>(() => RegisteredAction.VerifyBeforeLaunch(app));
        var source = new InventorySnapshot([app], true);
        Assert.IsFalse(CleanupReview.ForRegistrations(source, [app]).CanDelete(source));

        var current = new RegistryFactory([]).TryCreateFromRegistry(key, true)!;
        Assert.IsTrue(current.Rename("New name"));
        Assert.AreEqual("New name", key.GetValue("DisplayName"));
        Assert.IsFalse(current.Rename("Stale"));
    }

    [TestMethod]
    public void ModificationUsesTheWholeRegisteredCommandAndHonorsNoModify()
    {
        const string command = "\"C:\\Program Files\\Example\\maintain.exe\" /repair \"App ID\"";
        using var key = Registry.CurrentUser.CreateSubKey(Subkey);
        key.SetValue("DisplayName", _name);
        key.SetValue("ModifyPath", command);
        var reader = new RegistryFactory([]);
        var entry = reader.TryCreateFromRegistry(key, true)!;
        Assert.AreEqual(command, entry.ModifyPath);
        var info = UninstallManager.CreateModifyStartInfo(entry);
        Assert.AreEqual(@"C:\Program Files\Example\maintain.exe", info.FileName);
        Assert.AreEqual("/repair \"App ID\"", info.Arguments);
        Assert.IsFalse(info.UseShellExecute);
        key.SetValue("NoModify", 1);
        Assert.Throws<IOException>(() => RegisteredAction.VerifyBeforeLaunch(entry));
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateModifyStartInfo(reader.TryCreateFromRegistry(key, true)!));
    }

    [TestMethod]
    public void InstallerMaintenanceAlwaysTargetsTheSelectedProduct()
    {
        var product = Guid.NewGuid();
        var entry = new ApplicationUninstallerEntry
        {
            BundleProviderKey = product, UninstallerKind = UninstallerType.Msiexec,
            UninstallString = $"msiexec /x{product:B}", ModifyPath = $"msiexec /I {product:B} /qn"
        };
        var info = UninstallManager.CreateModifyStartInfo(entry);
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), info.FileName);
        Assert.AreEqual($"/I{product:B}", info.ArgumentList[0]);
        Assert.IsFalse(info.ArgumentList.Contains("/qn"));
        entry.ModifyPath = $"msiexec /i {Guid.NewGuid():B}";
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateModifyStartInfo(entry));
    }

    [TestMethod]
    [DataRow("remove.exe")]
    [DataRow(@"..\uninstall.exe")]
    [DataRow(@"C:\Apps\setup.msi")]
    [DataRow(@"C:\Apps\readme.txt")]
    [DataRow(@"C:\Apps\uninstall.bat")]
    [DataRow(@"C:\Apps\tool:stream.exe")]
    [DataRow(@"\\server\share\remote.exe")]
    public void UnverifiedExecutableCommandsNeverSearchPathOrOpenDocuments(string command)
    {
        var app = new ApplicationUninstallerEntry { UninstallString = command, ModifyPath = command };
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, false, "unused"));
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateModifyStartInfo(app));
    }

    [TestMethod]
    public void FileNamesAloneNeverProvideCommandsAndClearingTheCommandClearsTheOldTarget()
    {
        var app = new ApplicationUninstallerEntry
        {
            UninstallString = @"C:\Apps\Other.exe", SortedExecutables = [@"C:\Apps\uninstall-helper.exe"]
        };
        app.UninstallString = null;
        Assert.IsNull(app.UninstallerFullFilename);
        Assert.IsNull(app.UninstallerLocation);
        var manager = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(false, default));
        manager.AddMissingInformation(app);
        Assert.AreNotEqual(app.SortedExecutables[0], app.UninstallString);
        Assert.IsFalse(app.QuietUninstallPossible);
    }

    [TestMethod]
    public void DedicatedRemovalOnlyAcceptsARegistrationFromTheCurrentCompleteInventory()
    {
        var app = CreateRegistration();
        var source = new InventorySnapshot([app], true);
        Assert.Throws<InvalidOperationException>(() => CleanupReview.ForRegistrations(InventorySnapshot.Empty, [app]));
        Assert.Throws<IOException>(() => CleanupReview.ForRegistrations(source, [CreateRegistration()]));
        Assert.Throws<IOException>(() => CleanupReview.ForRegistrations(source, [app, app]));
        app.IsProtected = true;
        Assert.Throws<IOException>(() => CleanupReview.ForRegistrations(source, [app]));
        app.IsProtected = false;
        using var key = Registry.CurrentUser.OpenSubKey(Subkey, true)!;
        key.SetValue("NoRemove", 1);
        Assert.IsFalse(CleanupReview.ForRegistrations(source, [app]).CanDelete(source));
        key.DeleteValue("NoRemove");
        key.SetValue("WindowsInstaller", 1);
        Assert.IsFalse(CleanupReview.ForRegistrations(source, [app]).CanDelete(source));
        key.DeleteValue("WindowsInstaller");
        key.SetValue("DisplayName", "A different application");
        Assert.IsFalse(CleanupReview.ForRegistrations(source, [app]).CanDelete(source));
    }

    [TestMethod]
    public void RegistryProtectionIncludesAncestorAndInstallerBranchesAndAliasNames()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "App", IsRegistered = true };
        var source = new InventorySnapshot([app], true);
        foreach (var key in new[] { @"HKCU\Software", @"HKLM\Software\Wow6432Node",
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall", @"HKLM\Software\Classes\Installer\Components\X",
            @"HKLM\Software\Microsoft\Windows\CurrentVersion\Installer\UserData\A",
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\App\Nested",
            @"HKLM\Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Installer\Folders" })
        {
            app.RegistryPath = key;
            Assert.Throws<IOException>(() => CleanupReview.ForRegistrations(source, [app]));
            Assert.IsFalse(RegistryRemoval.Allows(new RegistryKeyJunk(key, app, null)), key);
        }
    }

    [TestMethod]
    public void ChangedRegistrationAndSharedKeysCannotBeRemoved()
    {
        var app = CreateRegistration();
        var alias = new ApplicationUninstallerEntry { RegistryPath = @"HKCU\" + Subkey };
        var shared = new InventorySnapshot([app, alias], true);
        Assert.IsFalse(CleanupReview.ForRegistrations(shared, [app]).CanDelete(shared));
        var source = new InventorySnapshot([app], true);
        var review = CleanupReview.ForRegistrations(source, [app]);
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
        using var key = Registry.CurrentUser.OpenSubKey(Subkey, true)!;
        key.SetValue("UninstallString", "changed");
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single()));
        Assert.AreEqual("changed", key.GetValue("UninstallString"));
    }

    [TestMethod]
    public void ConfirmedUnchangedRegistrationCanBeRemovedOnce()
    {
        var app = CreateRegistration();
        var source = new InventorySnapshot([app], true);
        var review = CleanupReview.ForRegistrations(source, [app]);
        var invalidated = 0;
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => invalidated++));
        review.Process(review.Actions.Single());
        Assert.AreEqual(1, invalidated);
        Assert.Throws<InvalidOperationException>(() => review.Process(review.Actions.Single()));
        using var key = Registry.CurrentUser.OpenSubKey(Subkey);
        Assert.IsNull(key);
    }

    [TestMethod]
    public void NestedChangesPreventRecyclingEvenWhenTheRootTimestampDidNotChange()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Example" };
        var directory = _root.CreateSubdirectory("Example");
        var file = Path.Combine(directory.CreateSubdirectory("Child").FullName, "payload.bin");
        File.WriteAllText(file, "original");
        var source = new InventorySnapshot([app], true);
        var folder = new Folder(directory, app);
        var review = new CleanupReview(source, _ => [folder]);
        Assert.IsTrue(review.TryBeginRemoval(source, [folder], () => { }));
        File.AppendAllText(file, " changed");
        folder.ValidateForRemoval();
        Assert.Throws<IOException>(() => review.Process(folder));
        Assert.IsFalse(folder.Called);
        Assert.AreEqual("original changed", File.ReadAllText(file));
    }

    [TestMethod]
    public void SharedDirectoryRulesAreIdenticalForTheHelperInventoryAndCleanup()
    {
        var app = new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.SimpleDelete };
        var source = new InventorySnapshot([app], true);
        var policy = new RemovalPolicy(source.Entries, []);
        foreach (var path in new[] { AppContext.BaseDirectory, Environment.SystemDirectory, Path.GetTempPath(),
                     _root.CreateSubdirectory("Common Files").FullName, _root.CreateSubdirectory("Owned").FullName })
        {
            app.InstallLocation = path;
            var allowed = path.EndsWith("Owned", StringComparison.Ordinal);
            Assert.AreEqual(allowed, FolderRemoval.IsCandidate(path), path);
            Assert.AreEqual(allowed, source.CanRemoveFolders([app]), path);
            Assert.AreEqual(allowed, policy.Allows(new Folder(new DirectoryInfo(path), app)), path);
        }
        var parent = _root.CreateSubdirectory("Parent");
        var custom = parent.CreateSubdirectory("Custom");
        var locations = new RemovalLocations([custom.FullName]);
        Assert.IsFalse(locations.Allows(parent.FullName, directory: true));
        Assert.IsFalse(locations.Allows(custom.FullName, directory: true));
        Assert.IsTrue(locations.Allows(Path.Combine(custom.FullName, "App"), directory: true));
    }

    private sealed class Folder(DirectoryInfo folder, ApplicationUninstallerEntry app) : FileSystemJunk(folder, app, null)
    {
        internal bool Called { get; private set; }
        internal override void Delete() => Called = true;
    }
}
