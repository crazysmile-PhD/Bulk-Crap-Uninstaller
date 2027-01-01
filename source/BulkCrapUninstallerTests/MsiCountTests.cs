#nullable enable
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Properties;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-46")]
public sealed class MsiCountTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(100)]
    public void EverySatelliteReportsTheCurrentProductCount(int count)
    {
        foreach (var (culture, template) in CompiledFormats.Read(typeof(Localisation).Assembly,
            Localisation.ResourceManager, nameof(Localisation.Progress_MSI_sub), "zh-Hant"))
            Assert.Contains(count.ToString(culture), string.Format(culture, template, count), culture.Name);
    }
}
