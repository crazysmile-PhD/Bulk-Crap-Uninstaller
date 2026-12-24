using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

        [TestMethod]
        public void PreexistingAndIgnoredProcessesAreExcludedAndLauncherRemainsOwnedByCaller()
        {
            using var current = Process.GetCurrentProcess();
            var existing = UninstallProcessWatch.CaptureRunningIds();
            Assert.IsTrue(existing.Contains(current.Id));
            using (var watch = new UninstallProcessWatch(current, existing, []))
                Assert.IsFalse(watch.Refresh(true, null));

            var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { current.ProcessName };
            using (var watch = new UninstallProcessWatch(current, [], ignored))
                Assert.IsFalse(watch.Refresh(true, null));
            Assert.IsFalse(current.HasExited);
        }

        [TestMethod]
        public void LauncherExitIsObservedAndExitCodeRemainsAvailable()
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                Arguments = "/d /c exit 7", UseShellExecute = false, CreateNoWindow = true
            });
            Assert.IsNotNull(process);
            using (var watch = new UninstallProcessWatch(process, [], []))
            {
                Assert.IsTrue(watch.WaitForLauncherExit(10000));
                Assert.IsFalse(watch.Refresh(true, null));
                Assert.IsFalse(watch.ObservationOnly);
            }
            Assert.AreEqual(7, process.ExitCode);
        }
    }
}
