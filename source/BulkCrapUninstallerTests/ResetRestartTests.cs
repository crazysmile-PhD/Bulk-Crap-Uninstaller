#nullable enable
using System;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-40")]
public sealed class ResetRestartTests
{
    [TestMethod]
    [DataRow("failure")]
    [DataRow("cancel")]
    [DataRow("success")]
    [DataRow("returnedWithoutClosing")]
    public void AResetCanOnlyDeleteOnceInsideItsOwnSuccessfulClose(string outcome)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "before");
            var resets = 0;
            var errors = 0;
            ExitGuard? guard = null;
            void Persist() => guard!.PersistSettings(() => File.WriteAllText(file, "updated"), () =>
            {
                resets++;
                File.Delete(file);
            });
            guard = new ExitGuard(() => outcome != "cancel", () =>
            {
                Assert.IsTrue(guard!.ResetSettingsRequested);
                if (outcome == "failure") throw new IOException("launch failed");
                if (outcome == "success")
                {
                    var closing = new FormClosingEventArgs(CloseReason.ApplicationExitCall, false);
                    guard.OnClosing(closing);
                    Assert.IsFalse(closing.Cancel);
                    Persist();
                    Persist();
                }
            }, error =>
            {
                Assert.IsInstanceOfType<IOException>(error);
                Assert.IsFalse(guard!.ResetSettingsRequested);
                errors++;
            });
            guard.Restart(resetSettings: true);
            Assert.IsFalse(guard.ResetSettingsRequested);
            Assert.AreEqual(outcome == "failure" ? 1 : 0, errors);
            if (outcome == "success")
            {
                Assert.AreEqual(1, resets);
                Assert.IsFalse(File.Exists(file));
            }
            else
            {
                Assert.AreEqual("before", File.ReadAllText(file));
                Persist();
                Assert.AreEqual(0, resets);
                Assert.AreEqual("updated", File.ReadAllText(file));
            }
        }
        finally { File.Delete(file); }
    }
}
