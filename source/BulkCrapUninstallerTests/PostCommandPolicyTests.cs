#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-36")]
public sealed class PostCommandPolicyTests
{
    [TestMethod]
    [DataRow("completed", true)]
    [DataRow("failed", true)]
    [DataRow("skipped", true)]
    [DataRow("aborted", false)]
    [DataRow("preFailed", false)]
    [DataRow("simulated", false)]
    public void OnlyANonAbortedRealBatchCanRunApprovedPostCommands(string scenario, bool post)
    {
        var simulate = scenario == "simulated";
        var settings = new Settings
        {
            ExternalEnable = true, AdvancedSimulate = simulate,
            ExternalPreCommands = "before", ExternalPostCommands = "after"
        };
        var ran = new List<string>();
        using var commands = new BatchCommands(UninstallOptions.Capture(settings, false, false), settings, command =>
        {
            ran.Add(command);
            return scenario == "preFailed" ? 1 : 0;
        });
        var progress = new LoadingProgress(CancellationToken.None);
        if (scenario == "preFailed") Assert.Throws<IOException>(() => commands.RunPreCommands(progress));
        else commands.RunPreCommands(progress);
        static BulkUninstallEntry Row(UninstallStatus status) => new(new ApplicationUninstallerEntry(), false, status);
        var first = Row(scenario switch
        {
            "aborted" => UninstallStatus.Paused,
            "skipped" => UninstallStatus.Skipped,
            _ => UninstallStatus.Completed
        });
        var second = Row(scenario == "failed" ? UninstallStatus.Failed : UninstallStatus.Skipped);
        using var task = UninstallManager.CreateBulkUninstallTask([first, second], new(false, simulate, false));
        Assert.IsFalse(commands.CanRunPostCommands(task));
        if (scenario == "aborted")
        {
            task.Start();
            task.Aborted = true;
            Assert.IsTrue(SpinWait.SpinUntil(() => task.Finished, TimeSpan.FromSeconds(10)));
            Assert.AreEqual(UninstallStatus.Skipped, first.CurrentStatus);
        }
        else task.RunToCompletion();
        if (commands.CanRunPostCommands(task)) commands.RunPostCommands(progress);
        string[] expected = simulate ? [] : post ? ["before", "after"] : ["before"];
        CollectionAssert.AreEqual(expected, ran);
    }
}
