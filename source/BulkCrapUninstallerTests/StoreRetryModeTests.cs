#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-93")]
public sealed class StoreRetryModeTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void OnlyDistinctInteractiveAlternativesAreOfferedAndRechecked(bool mixed, bool changeDuringPrompt)
    {
        var directory = Directory.CreateTempSubdirectory("bcu-store-retry-");
        try
        {
            var path = Path.Combine(directory.FullName, DiscoveryHelper.Store.FileName);
            File.WriteAllText(path, "");
            const string name = "Example.Widget_1.2.3.4_x64__8wekyb3d8bbwe";
            var command = $"\"{path}\" /uninstall \"{name}\"";
            var app = new ApplicationUninstallerEntry
            {
                DisplayName = "Store Widget", CacheIdOverride = name, UninstallerKind = UninstallerType.StoreApp,
                UninstallString = command, QuietUninstallString = command, IsValid = true
            };
            using var review = new UninstallConfirmation();
            review.SetEntries([app], true, false, true, false);
            var store = review.Selected.Single();
            var options = new BulkUninstallEntry.RunUninstallerOptions(false, true, false, null);
            Assert.IsTrue(store.UseQuietCommand(options));
            var quiet = UninstallManager.CreateStartInfo(app, true, directory.FullName);
            store.CompleteAttempt(options, 5);
            Assert.AreEqual(UninstallStatus.Failed, store.CurrentStatus);
            var entries = new List<BulkUninstallEntry> { store };
            var ordinary = new ApplicationUninstallerEntry
            {
                DisplayName = "Ordinary", UninstallString = "fixture.exe", QuietUninstallString = "fixture.exe /S"
            };
            if (mixed) entries.Add(new BulkUninstallEntry(ordinary, true, UninstallStatus.Failed));
            using var task = UninstallManager.CreateBulkUninstallTask(entries, new(true, false, false));
            task.RunToCompletion();
            var prompts = 0;
            var checks = 0;
            var completed = 0;
            using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), targets =>
            {
                checks++;
                Assert.AreSame(ordinary, targets.Single());
                return false;
            }, new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
            {
                Completed = _ => completed++,
                Retry = (_, names) =>
                {
                    prompts++;
                    Assert.AreEqual("Ordinary", names.Single());
                    if (changeDuringPrompt) ordinary.UninstallerKind = UninstallerType.StoreApp;
                    return true;
                }
            });
            window.RefreshProgress();
            window.RefreshProgress();
            Assert.AreEqual(mixed ? 1 : 0, prompts);
            Assert.AreEqual(mixed && !changeDuringPrompt ? 1 : 0, checks);
            Assert.AreEqual(1, completed);
            Assert.IsTrue(store.Finished);
            Assert.IsTrue(store.TryQueueInteractive());
            Assert.IsFalse(store.IsSilentPossible);
            var manual = UninstallManager.CreateStartInfo(app, false, directory.FullName);
            Assert.AreEqual(quiet.FileName, manual.FileName);
            CollectionAssert.AreEqual(quiet.ArgumentList.ToArray(), manual.ArgumentList.ToArray());
        }
        finally { directory.Delete(true); }
    }
}
