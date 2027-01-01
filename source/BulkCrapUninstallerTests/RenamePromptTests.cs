#nullable enable
using System;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-44")]
public sealed class RenamePromptTests
{
    [TestMethod]
    [DataRow("zh-Hant", "範例 程式 42")]
    [DataRow("zh-Hans", "示例 程序 {1}")]
    public void AllRenamePromptsIdentifyTheNameUsedByTheEditor(string cultureName, string name)
    {
        var app = new ApplicationUninstallerEntry { DisplayName = name };
        foreach (var (culture, template) in CompiledFormats.Read(typeof(Localisable).Assembly,
            Localisable.ResourceManager, nameof(Localisable.MainWindow_Rename_Description), cultureName))
        {
            var prompt = string.Format(culture, template, app.DisplayName);
            Assert.Contains(name, prompt, culture.Name);
        }
    }
}
