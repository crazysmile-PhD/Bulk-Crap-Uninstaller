using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using BulkCrapUninstaller;
using BulkCrapUninstaller.Controls;
using BulkCrapUninstaller.Functions;
using Klocman;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using App = UninstallTools.ApplicationUninstallerEntry;
using Labels = Klocman.Properties.Localisation;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ApplicationPropertyTests
{
    [TestMethod]
    public void UnitsUseBinaryThresholdsEvenWhenGroupKeysWouldOverflowAnInt()
    {
        const long mib = 1024;
        const long gib = mib * 1024;
        const long tib = gib * 1024;
        const long pib = tib * 1024;
        Assert.AreEqual(0L, FileSize.Empty.UnitKilobytes);
        Assert.AreEqual(1L, new FileSize(mib - 1).UnitKilobytes);
        Assert.AreEqual(Labels.FileSize_KB_Long, FileSize.GetUnitName(1000));
        Assert.AreEqual(mib, new FileSize(mib).UnitKilobytes);
        Assert.AreEqual(gib, new FileSize(tib - 1).UnitKilobytes);
        Assert.AreEqual(tib, new FileSize(tib).UnitKilobytes);
        Assert.AreEqual(tib, new FileSize(pib).UnitKilobytes);
        Assert.AreEqual(Labels.FileSize_TB_Long, FileSize.GetUnitName(pib));
        Assert.AreEqual($"1024 {Labels.FileSize_TB_Short}", new FileSize(pib).ToString());
        Assert.AreEqual(FileSize.Empty, FileSize.FromBytes(-1));
        Assert.AreEqual(new FileSize(long.MaxValue), FileSize.SumFileSizes([new(long.MaxValue), new(1)]));
    }

    [TestMethod]
    public void SizeXmlConsumesOnlyTheCurrentElementAndDoesNotDependOnUiCulture()
    {
        using var text = new StringReader("<Sizes><Size/><Size>1099511627776</Size><Size>-1</Size></Sizes>");
        using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        reader.ReadStartElement("Sizes");
        var size = new FileSize(1);
        size.ReadXml(reader);
        Assert.AreEqual(FileSize.Empty, size);
        size.ReadXml(reader);
        Assert.AreEqual(1099511627776L, size.Kilobytes);
        size.ReadXml(reader);
        Assert.AreEqual(FileSize.Empty, size);
        reader.ReadEndElement();
        Assert.IsTrue(reader.EOF);
    }

    [TestMethod]
    public void ExistingChoicesFollowTheCurrentLanguage()
    {
        var initial = CultureInfo.CurrentUICulture;
        try
        {
            var item = new Choice<YesNoAsk>(YesNoAsk.Yes, static value => value.GetLocalisedName());
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.AreEqual("Yes", item.ToString());
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            Assert.AreEqual("是", item.ToString());
            Assert.AreEqual("X64", Klocman.Tools.MachineType.X64.GetLocalisedName());
        }
        finally { CultureInfo.CurrentUICulture = initial; }
    }

    [TestMethod]
    public void ClipboardTemplatesRenderRepeatedAndEscapedFieldsWithoutReparsingData()
    {
        App[] apps = [new() { DisplayName = "A {Publisher}", Publisher = "Example" }, new() { DisplayName = "B" }];
        const string pattern = "{{Name}} {DisplayName} [{Publisher}] {DisplayName}";
        Assert.AreEqual("{Name} A {Publisher} [Example] A {Publisher}" + Environment.NewLine + "{Name} B [] B",
            ClipboardTemplate.Render(pattern, apps));
        Assert.Throws<FormatException>(() => ClipboardTemplate.Render("{Unsupported}", apps));
        Assert.Throws<FormatException>(() => ClipboardTemplate.Render("{DisplayName", apps));
        Assert.Throws<FormatException>(() => ClipboardTemplate.Render("{0}", apps));
        Assert.AreEqual(0, ClipboardTemplate.Render(pattern, []).Length);
    }

    [TestMethod]
    public void OverviewAndCopiesUseTheSameExplicitFields()
    {
        var app = new App { DisplayName = "Fictional product", Publisher = "Company", IsOrphaned = true };
        using var info = AppPropertiesGatherer.GetInfo(app, InfoType.Overview);
        var name = ApplicationProperty.FilterTargets[nameof(app.DisplayName)];
        Assert.AreEqual(app.DisplayName, name.Read(app));
        Assert.IsTrue(info.Rows.Cast<System.Data.DataRow>().Any(row =>
            row[0].Equals(name.DisplayName) && row[1].Equals(app.DisplayName)));
        Assert.AreEqual(app.DisplayName, ClipboardTemplate.Render($"{{{name.Id}}}", [app]));
        Assert.IsFalse(app.CertificateChecked);
        Assert.IsFalse(ApplicationProperty.FilterTargets.ContainsKey(nameof(app.CacheIdOverride)));
    }

    [TestMethod]
    public void FileInfoShowsTheChosenExecutableAndNeverSubstitutesInstallerHostMetadata()
    {
        var path = typeof(ApplicationPropertyTests).Assembly.Location;
        var app = new App { UninstallerFullFilename = path };
        using var details = AppPropertiesGatherer.GetInfo(app, InfoType.FileInfo);
        Assert.IsTrue(details.Rows.Cast<System.Data.DataRow>().Any(row =>
            row[0].Equals(Labels.FileInfo_FullName) && row[1].Equals(path)));
        app.UninstallerKind = UninstallerType.Msiexec;
        using var msi = AppPropertiesGatherer.GetInfo(app, InfoType.FileInfo);
        Assert.AreEqual(1, msi.Rows.Count);
        Assert.AreEqual(BulkCrapUninstaller.Properties.Localisable.PropertiesWindow_Table_ErrorMsi, msi.Rows[0][1]);
    }
}
