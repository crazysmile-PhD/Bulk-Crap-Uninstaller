#nullable enable
using System;
using System.IO;
using System.Windows.Forms;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[STATestClass]
internal sealed class PromptTests
{
    [TestMethod]
    public void EnterDismissesAndEscapeDoesNotRecordAChoice()
    {
        CmbBasicSettings[] prompts = [
            new(null, null, "Information", null, "OK"),
            new("Confirm", null, "Remove?", null, "Remove", "Cancel"),
            new("Confirm", null, "Backup?", null, "Create", "Skip", "Cancel")
        ];
        foreach (var prompt in prompts)
        {
            var page = CustomMessageBox.CreatePage(prompt, null);
            Assert.IsTrue(page.AllowCancel);
            Assert.IsFalse(page.EnableLinks);
            Assert.AreSame(page.Buttons[^1], page.DefaultButton);
            Assert.AreEqual(CustomMessageBox.PressedButton.Right, CustomMessageBox.GetChoice(page, page.DefaultButton!));
            Assert.AreEqual(CustomMessageBox.PressedButton.None, CustomMessageBox.GetChoice(page, TaskDialogButton.Cancel));
            if (page.Buttons.Count >= 2)
                Assert.AreEqual(CustomMessageBox.PressedButton.Middle, CustomMessageBox.GetChoice(page, page.Buttons[^2]));
            if (page.Buttons.Count == 3)
                Assert.AreEqual(CustomMessageBox.PressedButton.Left, CustomMessageBox.GetChoice(page, page.Buttons[0]));
        }
    }

    [TestMethod]
    public void RememberingAnAnswerDoesNotDisableCancellation()
    {
        var page = CustomMessageBox.CreatePage(new("Confirm", null, null, null, "Create", "Skip", "Cancel"),
            new CmbCheckboxSettings("Remember") { DisableMiddleButton = true });
        var check = page.Verification!;
        Assert.IsFalse(check.Checked);
        check.Checked = true;
        Assert.IsTrue(page.DefaultButton!.Enabled);
        Assert.IsTrue(page.AllowCancel);
    }

    [TestMethod]
    public void BinariesAreRecognizedWithoutVersionTables()
    {
        foreach (var path in new[] { "Win11-ARM64", "Win99.x64", "BINARIES", "client64", "Application", "-aarch64", ".ia-32", "x86-64" })
            Assert.IsTrue(AppExecutablesSearcher.IsBinaryDirectory(path), path);
        foreach (var path in new[] { "", ".app", "data", "en-US", "user-x64", "docs" })
            Assert.IsFalse(AppExecutablesSearcher.IsBinaryDirectory(path), path);
    }

    [TestMethod]
    public void FeatureCommandsUseTheSystemBinaryAndNeverTheLocalizedCaption()
    {
        var entry = WindowsFeatureFactory.CreateEntry("Feature-1.2_Test", "Example \" /unrelated");
        Assert.IsNotNull(entry);
        var executable = "\"" + Path.Combine(Environment.SystemDirectory, "Dism.exe") + "\"";
        Assert.AreEqual(executable + " /norestart /online /disable-feature /featurename=\"Feature-1.2_Test\"", entry.UninstallString);
        Assert.AreEqual(executable + " /norestart /quiet /online /disable-feature /featurename=\"Feature-1.2_Test\"", entry.QuietUninstallString);
        Assert.IsNull(WindowsFeatureFactory.CreateEntry("Fake\" /other", "Name"));
        Assert.IsNull(WindowsFeatureFactory.CreateEntry(null, "Name"));
    }
}
