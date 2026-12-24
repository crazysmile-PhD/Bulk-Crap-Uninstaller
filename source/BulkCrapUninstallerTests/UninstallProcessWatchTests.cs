using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class UninstallProcessWatchTests
{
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
