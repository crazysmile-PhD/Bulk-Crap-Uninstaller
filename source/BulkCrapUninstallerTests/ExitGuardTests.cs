#nullable enable
using System;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Controls;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P1Regression")]
public sealed class ExitGuardTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-exit-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    [DataRow("save", true)]
    [DataRow("discard", true)]
    [DataRow("cancel", false)]
    [DataRow("failure", false)]
    public void AllExitRoutesRespectOneSaveDecision(string choice, bool allowed)
    {
        foreach (var route in new[] { "close", "exit", "restart", "reset", "self" })
        {
            using var filters = new AdvancedFilters();
            filters.LoadUninstallList(new UninstallList());
            filters.AddSelected([new ApplicationUninstallerEntry { DisplayName = "Example" }], false);
            Assert.IsTrue(filters.UnsavedChanges);
            var path = Path.Combine(_root.FullName, route + ".bcul");
            var prompts = 0;
            var saves = 0;
            var actions = 0;
            bool Confirm() => filters.AskToSaveUnsaved(() =>
            {
                prompts++;
                return choice switch
                {
                    "cancel" => MessageBoxes.PressedButton.Cancel,
                    "discard" => MessageBoxes.PressedButton.No,
                    _ => MessageBoxes.PressedButton.Yes
                };
            }, () =>
            {
                saves++;
                return choice != "failure" && filters.Save(path);
            });

            ExitGuard? guard = null;
            void PerformExit()
            {
                Assert.AreEqual(1, prompts, route);
                Assert.AreEqual(route == "reset", guard!.ResetSettingsRequested);
                actions++;
                var closing = new FormClosingEventArgs(CloseReason.ApplicationExitCall, false);
                guard.OnClosing(closing);
                Assert.IsFalse(closing.Cancel);
            }
            guard = new ExitGuard(Confirm, PerformExit);
            if (route is "close" or "exit")
            {
                var reason = route == "close" ? CloseReason.UserClosing : CloseReason.ApplicationExitCall;
                var closing = new FormClosingEventArgs(reason, false);
                guard.OnClosing(closing);
                Assert.AreEqual(!allowed, closing.Cancel, route);
            }
            else
            {
                if (route == "self") guard.SelfUninstall(PerformExit);
                else guard.Restart(resetSettings: route == "reset");
                Assert.AreEqual(allowed ? 1 : 0, actions, route);
            }
            Assert.IsFalse(guard.ResetSettingsRequested, route);
            Assert.AreEqual(1, prompts, route);
            Assert.AreEqual(choice is "save" or "failure" ? 1 : 0, saves, route);
            Assert.AreEqual(choice != "save", filters.UnsavedChanges, route);
            Assert.AreEqual(choice == "save", File.Exists(path), route);
            if (choice == "save") Assert.HasCount(1, UninstallList.ReadFromFile(path).Filters);
        }
    }

    [TestMethod]
    public void FailedLaunchDoesNotApproveFutureExitsOrLeaveResetArmed()
    {
        var prompts = 0;
        var guard = new ExitGuard(() => ++prompts == 1, () => throw new IOException("fixture"));
        Assert.Throws<IOException>(() => guard.Restart(resetSettings: true));
        Assert.IsFalse(guard.ResetSettingsRequested);
        var closing = new FormClosingEventArgs(CloseReason.ApplicationExitCall, false);
        guard.OnClosing(closing);
        Assert.IsTrue(closing.Cancel);
        Assert.AreEqual(2, prompts);
    }

    [TestMethod]
    public void AlreadyCancelledAndShutdownEventsDoNotPromptOrClearCancellation()
    {
        var guard = new ExitGuard(() => throw new AssertFailedException(), () => Assert.Fail());
        var closing = new FormClosingEventArgs(CloseReason.ApplicationExitCall, true);
        guard.OnClosing(closing);
        Assert.IsTrue(closing.Cancel);
        var shutdown = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
        guard.OnClosing(shutdown);
        Assert.IsFalse(shutdown.Cancel);
    }

    [TestMethod]
    public void ASecondExitWhileTheSavePromptIsOpenCannotStartASecondAction()
    {
        ExitGuard? guard = null;
        var actions = 0;
        guard = new ExitGuard(() =>
        {
            var nested = new FormClosingEventArgs(CloseReason.ApplicationExitCall, false);
            guard!.OnClosing(nested);
            Assert.IsTrue(nested.Cancel);
            guard.SelfUninstall(() => Assert.Fail());
            return true;
        }, () => actions++);
        guard.Restart();
        Assert.AreEqual(1, actions);
    }
}
