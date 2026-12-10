using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools.Startup.Normal;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class StartupApprovedReadTests
{
    [TestMethod]
    public void ReadingMissingStartupApprovalDoesNotCreateAKey()
    {
        var path = @"Software\BCUninstaller.Nonexistent." + Guid.NewGuid().ToString("N");
        using (var before = Registry.CurrentUser.OpenSubKey(path)) Assert.IsNull(before);
        Assert.IsFalse(NewStartupDisable.ReadDisabledState(@"HKEY_CURRENT_USER\" + path, "item"));
        using (var after = Registry.CurrentUser.OpenSubKey(path)) Assert.IsNull(after);
    }
}
