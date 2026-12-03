using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class UninstallTaskIsolationTests
    {
        [TestMethod]
        public void MissingDaemonDisablesOnlyTheCurrentSimulatedTask()
        {
            var daemon = new AutomationDaemonOptions { Enabled = true, HelperExists = false, HelperPath = "unused" };
            BulkUninstallTask NewTask()
            {
                var app = new ApplicationUninstallerEntry
                {
                    DisplayName = "Synthetic test app", IsRegistered = false,
                    UninstallerKind = UninstallerType.Unknown,
                    UninstallString = @"C:\synthetic\unused.exe",
                    QuietUninstallString = @"C:\synthetic\unused.exe /quiet"
                };
                var entry = new BulkUninstallEntry(app, true, UninstallStatus.Waiting);
                return UninstallManager.CreateBulkUninstallTask(new[] { entry },
                    new BulkUninstallConfiguration(false, true, true, false, false, daemon));
            }

            using var first = NewTask();
            using var second = NewTask();
            first.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => first.Finished, TimeSpan.FromSeconds(20)), "Simulated task timed out");

            Assert.AreEqual(UninstallStatus.Completed, first.AllUninstallersList[0].CurrentStatus);
            Assert.IsFalse(first.QuietAutomationEnabled);
            Assert.IsTrue(second.QuietAutomationEnabled);
            Assert.IsTrue(daemon.Enabled);
        }
    }
}
