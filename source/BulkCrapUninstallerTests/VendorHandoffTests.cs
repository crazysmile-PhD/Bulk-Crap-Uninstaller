using UninstallTools.Junk;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Functions;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class VendorHandoffTests
{
    [TestMethod]
    public void VendorHandoffNeverProvesRemoval()
    {
        foreach (var kind in new[] { UninstallerType.Steam, UninstallerType.Oculus })
        {
            Assert.IsTrue(BulkUninstallEntry.IsVendorHandoff(kind, 0x40002001, false));
            Assert.IsTrue(BulkUninstallEntry.IsVendorHandoff(kind, null, false));
            Assert.IsFalse(BulkUninstallEntry.IsVendorHandoff(kind, 5, false));
            Assert.IsFalse(BulkUninstallEntry.IsVendorHandoff(kind, null, true));
        }
        Assert.IsFalse(BulkUninstallEntry.IsVendorHandoff(UninstallerType.Msiexec, 0x40002001, false));
    }
    [TestMethod]
    public void VendorCleanupRequiresConfirmationForEveryEligibleStatus()
    {
        foreach (var kind in new[] { UninstallerType.Steam, UninstallerType.Oculus })
        foreach (var status in new[] { UninstallStatus.Unconfirmed, UninstallStatus.Completed, UninstallStatus.Invalid, UninstallStatus.Skipped })
        {
            var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry { UninstallerKind = kind }, false, status);
            Assert.IsFalse(JunkManager.CanReviewCompleted(entry));
            Assert.AreEqual(status is UninstallStatus.Unconfirmed or UninstallStatus.Completed,
                AppUninstaller.RequiresVendorConfirmation(entry));
        }
        var normal = new BulkUninstallEntry(new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Msiexec }, false, UninstallStatus.Completed);
        normal.ForceFinished();
        Assert.IsTrue(JunkManager.CanReviewCompleted(normal));
        Assert.IsFalse(AppUninstaller.RequiresVendorConfirmation(normal));
    }
    [TestMethod]
    public void StoreCommandsAreRebuiltFromValidatedIdentity()
    {
        var root = Directory.CreateTempSubdirectory("bcu-store-command-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "SteamHelper.exe"), string.Empty);
            File.WriteAllText(Path.Combine(root.FullName, "OculusHelper.exe"), string.Empty);
            var steam = new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Steam, RatingId = "Steam App 123",
                UninstallString = "cmd.exe /c dangerous", QuietUninstallString = "cmd.exe /c dangerous" };
            var request = UninstallManager.CreateStoreStartInfo(steam, root.FullName);
            Assert.AreEqual(Path.Combine(root.FullName, "SteamHelper.exe"), request.FileName);
            CollectionAssert.AreEqual((string[])["uninstall", "123"], request.ArgumentList.ToArray());
            steam.RatingId = "Steam App 123;dangerous";
            Assert.Throws<IOException>(() => UninstallManager.CreateStoreStartInfo(steam, root.FullName));

            var oculus = new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Oculus, RatingId = "sample-game",
                DisplayName = "Sample Game", InstallLocation = Path.Combine(root.FullName, "Software", "sample-game"),
                UninstallString = "cmd.exe /c dangerous" };
            request = UninstallManager.CreateStoreStartInfo(oculus, root.FullName);
            Assert.AreEqual(Path.Combine(root.FullName, "OculusHelper.exe"), request.FileName);
            CollectionAssert.AreEqual(new[] { "/uninstall", "sample-game", root.FullName, "Sample Game" }, request.ArgumentList.ToArray());
            oculus.InstallLocation = Path.Combine(root.FullName, "Software", "other-game");
            Assert.Throws<IOException>(() => UninstallManager.CreateStoreStartInfo(oculus, root.FullName));
        }
        finally { root.Delete(true); }
    }
}
