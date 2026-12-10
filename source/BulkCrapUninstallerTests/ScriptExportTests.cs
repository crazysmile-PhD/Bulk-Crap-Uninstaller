using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ScriptExportTests
{
    private static ApplicationUninstallerEntry Entry(string command) =>
        new() { DisplayName = "Example", IsValid = true, UninstallString = command };

    [TestMethod]
    public void BatchEncodesArgumentsAsDataAndPreviewsBeforeConfirmation()
    {
        const string args = "/S \"x & calc.exe\" ; Write-Host INJECTED";
        var app = Entry("\"C:\\Program Files\\Example\\uninstall.exe\" " + args);
        var plan = ScriptExportService.CreateBatchPlan(new[] { app });
        Assert.AreEqual(1, plan.Included.Count);
        Assert.AreEqual(0, plan.Skipped.Count);
        Assert.IsFalse(plan.Content.Contains("INJECTED", StringComparison.Ordinal));
        var payloads = Regex.Matches(plan.Content, @"-EncodedCommand ([A-Za-z0-9+/=]+)")
            .Select(x => Encoding.Unicode.GetString(Convert.FromBase64String(x.Groups[1].Value))).ToArray();
        Assert.AreEqual(2, payloads.Length);
        var encodedArgs = Convert.ToBase64String(Encoding.UTF8.GetBytes(args));
        Assert.IsTrue(payloads.All(x => x.Contains(encodedArgs, StringComparison.Ordinal)));
        Assert.IsFalse(payloads.Any(x => x.Contains("INJECTED", StringComparison.Ordinal)));
        Assert.IsFalse(payloads[0].Contains("Start-Process", StringComparison.Ordinal));
        Assert.IsTrue(payloads[1].Contains("Start-Process", StringComparison.Ordinal));
        Assert.IsTrue(plan.Content.IndexOf("-EncodedCommand", StringComparison.Ordinal) < plan.Content.IndexOf("choice /C", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BatchRejectsShellsUntrustedMsiAndUnsupportedEntries()
    {
        var entries = new[]
        {
            Entry("C:\\Windows\\System32\\cmd.exe /c calc"),
            Entry("msiexec.exe /X{12345678-1234-1234-1234-1234567890ab} & calc"),
            Entry("C:\\Temp\\payload.bat"),
            Entry("\"C:\\Example\\uninstall.exe\" /S\r\necho injected"),
            new ApplicationUninstallerEntry { IsValid = true, IsProtected = true, UninstallString = "C:\\Example\\uninstall.exe" },
            new ApplicationUninstallerEntry { IsValid = true, UninstallerKind = UninstallerType.SimpleDelete, UninstallString = "C:\\Example\\uninstall.exe" },
            Entry("msiexec.exe /X{12345678-1234-1234-1234-1234567890ab} /qn /norestart")
        };
        var plan = ScriptExportService.CreateBatchPlan(entries);
        Assert.AreEqual(1, plan.Included.Count);
        Assert.AreSame(entries[6], plan.Included[0]);
        Assert.AreEqual(6, plan.Skipped.Count);
    }

    [TestMethod]
    public void StoreExportAcceptsOnlyValidUnprotectedPackageNames()
    {
        var valid = new ApplicationUninstallerEntry { IsValid = true, UninstallerKind = UninstallerType.StoreApp,
            Comment = "Vendor.App_1.2.3.4_x64__8wekyb3d8bbwe" };
        var malicious = new ApplicationUninstallerEntry { IsValid = true, UninstallerKind = UninstallerType.StoreApp,
            Comment = "Vendor.App_1.2.3.4_x64__8wekyb3d8bbwe'; Start-Process calc; #" };
        var protectedApp = new ApplicationUninstallerEntry { IsValid = true, IsProtected = true,
            UninstallerKind = UninstallerType.StoreApp, Comment = valid.Comment };
        var systemApp = new ApplicationUninstallerEntry { IsValid = true, SystemComponent = true,
            UninstallerKind = UninstallerType.StoreApp, Comment = valid.Comment };
        var plan = ScriptExportService.CreateStorePlan(new[] { valid, malicious, protectedApp, systemApp, Entry("x") });
        Assert.AreEqual(1, plan.Included.Count);
        Assert.AreEqual(4, plan.Skipped.Count);
        StringAssert.Contains(plan.Content, "Remove-AppxPackage -Package '" + valid.Comment + "'");
        Assert.IsFalse(plan.Content.Contains("Start-Process calc", StringComparison.Ordinal));
        Assert.IsTrue(plan.Content.IndexOf("Write-Host", StringComparison.Ordinal) < plan.Content.IndexOf("Read-Host", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WriterRejectsEmptyOrWrongKindAndDoesNotExecuteTheScript()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-script-export-");
        try
        {
            var file = Path.Combine(folder.FullName, "out.bat");
            var empty = ScriptExportService.CreateBatchPlan(Array.Empty<ApplicationUninstallerEntry>());
            Assert.Throws<InvalidOperationException>(() => ScriptExportService.WriteBatch(file, empty));
            Assert.IsFalse(File.Exists(file));
            var valid = ScriptExportService.CreateBatchPlan(new[] { Entry("C:\\Example\\uninstall.exe") });
            Assert.Throws<ArgumentException>(() => ScriptExportService.WriteStore(file, valid));
            ScriptExportService.WriteBatch(file, valid);
            var bytes = File.ReadAllBytes(file);
            Assert.AreEqual((byte)'@', bytes[0]);
            Assert.AreEqual(valid.Content, File.ReadAllText(file, Encoding.ASCII));
        }
        finally { folder.Delete(true); }
    }
}
