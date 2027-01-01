#nullable enable
using System;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-45")]
public sealed class FailedNamesTests
{
    [TestMethod]
    [DataRow("First program", "Δεύτερη εφαρμογή")]
    [DataRow("測試 A", "App {2}")]
    public void ForceRunFailuresListEveryBlockedProgram(string first, string second)
    {
        var names = string.Join("\n", first, second);
        foreach (var (culture, template) in CompiledFormats.Read(typeof(Localisable).Assembly,
            Localisable.ResourceManager, nameof(Localisable.MessageBoxes_ForceRunUninstallFailedError_Message), "el"))
            Assert.Contains(names, string.Format(culture, template, names), culture.Name);
    }
}
