using System.Reflection;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfForceUninstallTests
{
    [TestMethod]
    public void MissingUninstallerDoesNotPreventForceUninstall()
    {
        var entry = new ApplicationUninstallerEntry { DisplayName = "Broken app", IsValid = false };
        Assert.IsTrue(CanForce(entry));
    }

    [TestMethod]
    public void ExamplesProtectedAndSystemComponentsAreExcluded()
    {
        var example = DemoDataService.CreateExample();
        example.IsProtected = false;
        Assert.IsFalse(CanForce(example));
        Assert.IsFalse(CanForce(new ApplicationUninstallerEntry { IsProtected = true }));
        Assert.IsFalse(CanForce(new ApplicationUninstallerEntry { SystemComponent = true }));
        Assert.IsFalse(CanForce(null));
    }

    [TestMethod]
    [DataRow(UninstallerType.WindowsFeature)]
    [DataRow(UninstallerType.WindowsUpdate)]
    public void WindowsFeaturesAndUpdatesAreExcluded(UninstallerType kind) =>
        Assert.IsFalse(CanForce(new ApplicationUninstallerEntry { UninstallerKind = kind }));

    [TestMethod]
    [DataRow(UninstallerType.Steam)]
    [DataRow(UninstallerType.Oculus)]
    [DataRow(UninstallerType.StoreApp)]
    public void VendorApplicationsCanBeReviewed(UninstallerType kind) =>
        Assert.IsTrue(CanForce(new ApplicationUninstallerEntry { UninstallerKind = kind }));

    private static bool CanForce(ApplicationUninstallerEntry entry)
    {
        var window = typeof(AppPreferences).Assembly.GetType("BCU.Wpf.MainWindow", true);
        return (bool)window.GetMethod("CanForceUninstall", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { entry });
    }
}
