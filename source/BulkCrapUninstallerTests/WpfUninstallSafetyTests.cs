using System.Threading;
using System.Threading.Tasks;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfUninstallSafetyTests
{
    [TestMethod]
    public async Task InvalidProtectedAndFolderDeletionEntriesAreNotExecuted()
    {
        var entries = new[]
        {
            new ApplicationUninstallerEntry { DisplayName = "Invalid", IsValid = false },
            new ApplicationUninstallerEntry { DisplayName = "Protected", IsValid = true, IsProtected = true },
            new ApplicationUninstallerEntry { DisplayName = "Folder", IsValid = true, UninstallerKind = UninstallerType.SimpleDelete },
            new ApplicationUninstallerEntry { DisplayName = "No command", IsValid = true }
        };

        var results = await new UninstallService().UninstallAsync(entries, null);

        CollectionAssert.AreEqual(new[] { UninstallStatus.Invalid, UninstallStatus.Protected,
            UninstallStatus.Skipped, UninstallStatus.Invalid },
            System.Array.ConvertAll(System.Linq.Enumerable.ToArray(results), result => result.Status));
    }

    [TestMethod]
    public async Task FictionalExampleIsAlwaysSkipped()
    {
        var example = DemoDataService.CreateExample();
        example.IsProtected = false;
        example.UninstallString = "must-not-run.exe";
        var results = await new UninstallService().UninstallAsync(new[] { example }, null);
        Assert.AreEqual(UninstallStatus.Skipped, results[0].Status);
    }

    [TestMethod]
    public async Task StopBeforeStartingSkipsEveryQueuedEntry()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var entries = new[] { new ApplicationUninstallerEntry { DisplayName = "Queued", IsValid = true, UninstallString = "must-not-run.exe" } };

        var results = await new UninstallService().UninstallAsync(entries, null, stop.Token);

        Assert.AreEqual(UninstallStatus.Skipped, results[0].Status);
    }
}
