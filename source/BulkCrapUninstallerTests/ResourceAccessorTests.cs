using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using Bcu.CommandLine;
using Klocman.Resources;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ResourceAccessorTests
{
    [TestMethod]
    [DataRow(typeof(BulkCrapUninstaller.Properties.Localisable))]
    [DataRow(typeof(BulkCrapUninstaller.Properties.Resources))]
    [DataRow(typeof(Klocman.Forms.Tools.Buttons))]
    [DataRow(typeof(Klocman.Properties.Localisation))]
    [DataRow(typeof(Klocman.Properties.Resources))]
    [DataRow(typeof(CommonStrings))]
    [DataRow(typeof(UninstallTools.Properties.Localisation))]
    [DataRow(typeof(UniversalUninstaller.Properties.Localisation))]
    [DataRow(typeof(UniversalUninstaller.Properties.Resources))]
    [DataRow(typeof(Messages))]
    public void EveryNeutralResourceHasAStaticTypedAccessor(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        Assert.IsTrue(type.IsAbstract && type.IsSealed, $"{type} should be a static class.");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var manager = type.GetProperty("ResourceManager", flags)?.GetValue(null) as ResourceManager;
        Assert.IsNotNull(manager);
        Assert.AreEqual(type.FullName, manager.BaseName);
        var resources = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false);
        Assert.IsNotNull(resources);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            foreach (DictionaryEntry item in resources)
            {
                var key = (string)item.Key;
                var property = type.GetProperty(key.Replace('.', '_'), flags);
                Assert.IsNotNull(property, key);
                Assert.AreEqual(item.Value?.GetType(), property.PropertyType, key);
                var value = property.GetValue(null);
                Assert.IsNotNull(value, key);
                if (item.Value is string text) Assert.AreEqual(text, value, key);
            }
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [TestMethod]
    [DoNotParallelize]
    public void ResourceCultureOverrideIsIndependentOfUiCultureAndCanBeReset()
    {
        var previous = CultureInfo.CurrentUICulture;
        var original = Messages.Culture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-TW");
            Messages.Culture = CultureInfo.InvariantCulture;
            Assert.AreEqual("Display name", Messages.Name);
            Assert.AreEqual("全選", CommonStrings.SelectAll);

            Messages.Culture = null;
            Assert.AreEqual("顯示名稱", Messages.Name);
        }
        finally
        {
            Messages.Culture = original;
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
