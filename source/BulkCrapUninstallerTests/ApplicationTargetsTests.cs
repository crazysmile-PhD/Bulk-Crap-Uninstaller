using System;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Functions;
using Klocman.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ApplicationTargetsTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-target-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static ApplicationUninstallerEntry Entry(DirectoryInfo folder) =>
        new() { DisplayName = folder.Name, InstallLocation = folder.FullName };

    [TestMethod]
    public void SelectsOnlyAnExactInstallationOrItsKnownExecutableDirectory()
    {
        var root = _root.CreateSubdirectory("Foo");
        var sibling = _root.CreateSubdirectory("FooBar");
        var bin = root.CreateSubdirectory("bin");
        var data = root.CreateSubdirectory("User data");
        var example = Entry(root);
        example.SortedExecutables = [Path.Combine(bin.FullName, "foo.exe")];
        var other = Entry(sibling);
        var inventory = new InventorySnapshot([other, example], true);
        Assert.AreSame(example, ApplicationTargets.Find(inventory, [root], false, default).Single());
        Assert.AreSame(example, ApplicationTargets.Find(inventory, [bin, root], false, default).Single());
        Assert.AreSame(other, ApplicationTargets.Find(inventory, [sibling], false, default).Single());
        Assert.IsEmpty(ApplicationTargets.Find(inventory, [data], false, default));
        Assert.IsEmpty(ApplicationTargets.Find(inventory, [root.CreateSubdirectory("AppData")], false, default));
        Assert.IsEmpty(ApplicationTargets.Find(inventory, [_root], false, default));
    }

    [TestMethod]
    public void SharedAndProtectedDirectoriesCannotChooseAnArbitraryOwner()
    {
        var app = _root.CreateSubdirectory("Suite");
        var plugin = app.CreateSubdirectory("Plugin");
        var suite = Entry(app);
        Assert.IsEmpty(ApplicationTargets.Find(new InventorySnapshot([suite, Entry(app)], true), [app], false, default));
        var inventory = new InventorySnapshot([suite, Entry(plugin)], true);
        Assert.IsEmpty(ApplicationTargets.Find(inventory, [app], false, default));
        Assert.AreEqual("Plugin", ApplicationTargets.Find(inventory, [plugin], false, default).Single().DisplayName);
        suite.IsProtected = true;
        Assert.IsEmpty(ApplicationTargets.Find(new InventorySnapshot([suite], true), [app], false, default));
    }

    [TestMethod]
    public void ShortcutCyclesMissingPathsAndRelativeTargetsAreIgnored()
    {
        var app = _root.CreateSubdirectory("App");
        var one = Path.Combine(app.FullName, "one.lnk");
        var two = Path.Combine(app.FullName, "two.lnk");
        var exe = Path.Combine(app.FullName, "app.exe");
        File.WriteAllText(one, "");
        File.WriteAllText(two, "");
        File.WriteAllText(exe, "fixture");
        Assert.IsEmpty(ApplicationTargets.Directories([one], path => path == one ? two : one));
        Assert.IsEmpty(ApplicationTargets.Directories([one], _ => "relative.exe"));
        Assert.IsEmpty(ApplicationTargets.Directories([Path.Combine(app.FullName, "missing.exe")]));
        Assert.AreEqual(app.FullName, ApplicationTargets.Directories([one, exe, app.FullName], _ => exe).Single().FullName);
    }

    [TestMethod]
    public void WindowCaptureRequiresTheSameHandleProcessLifetimeAndExecutable()
    {
        var window = new WindowIdentity(23, 42, DateTime.UnixEpoch, @"C:\Apps\A.exe");
        Assert.AreNotEqual(window, window with { Handle = 24 });
        Assert.AreNotEqual(window, window with { ProcessId = 43 });
        Assert.AreNotEqual(window, window with { Started = window.Started.AddMinutes(1) });
        Assert.AreNotEqual(window, window with { FileName = @"C:\Apps\B.exe" });
        Assert.IsNull(WindowIdentity.Read(0));
    }

    [TestMethod]
    public void UnknownAppCanOnlyBeReviewedAgainstTheOriginalCompleteInventory()
    {
        var standalone = _root.CreateSubdirectory("Standalone");
        var installed = Entry(_root.CreateSubdirectory("Installed"));
        File.WriteAllText(Path.Combine(standalone.FullName, "Example.exe"), "fixture");
        var complete = new InventorySnapshot([installed], true);
        var partial = new InventorySnapshot([installed], false);
        Assert.IsEmpty(ApplicationTargets.Find(partial, [standalone], false, default));
        var app = ApplicationTargets.Find(complete, [standalone], false, default).Single();
        Assert.AreEqual(standalone.FullName, app.InstallLocation);
        Assert.AreEqual(UninstallerType.SimpleDelete, app.UninstallerKind);
        Assert.IsFalse(complete.CanRemoveFolders([app]));
        Assert.IsTrue(complete.IncludingPickedApplications([app]).CanRemoveFolders([app]));
        Assert.IsFalse(partial.IncludingPickedApplications([app]).CanRemoveFolders([app]));
        Assert.HasCount(1, complete.Entries);
        Assert.Throws<OperationCanceledException>(() => ApplicationTargets.Find(complete,
            [standalone], false, new CancellationToken(true)));
    }
}
