#nullable enable
using System;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PortableSettingsProvider;
using Provider = PortableSettingsProvider.PortableSettingsProvider;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    [DoNotParallelize]
    public class PortableSettingsProviderTests
    {
        [TestMethod]
        public void InvalidSettingsRootIsReplacedAndValuesRoundTrip()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-settings-");
            var oldPath = Provider.AppSettingsPathOverride;
            var oldName = Provider.ApplicationNameOverride;
            try
            {
                Provider.AppSettingsPathOverride = folder.FullName;
                Provider.ApplicationNameOverride = "test";
                File.WriteAllText(Path.Combine(folder.FullName, "test.settings"), "<WrongRoot />");

                var local = new SettingsProperty("Local") { PropertyType = typeof(string), SerializeAs = SettingsSerializeAs.String, DefaultValue = "default" };
                var roaming = new SettingsProperty("Roaming") { PropertyType = typeof(string), SerializeAs = SettingsSerializeAs.String, DefaultValue = "default" };
                roaming.Attributes.Add(typeof(SettingsManageabilityAttribute), new SettingsManageabilityAttribute(SettingsManageability.Roaming));
                var values = new SettingsPropertyValueCollection
                {
                    new SettingsPropertyValue(local) { SerializedValue = "local-value" },
                    new SettingsPropertyValue(roaming) { SerializedValue = "roaming-value" }
                };
                var properties = new SettingsPropertyCollection { local, roaming };
                var context = new SettingsContext();
                new Provider().SetPropertyValues(context, values);

                var read = new Provider().GetPropertyValues(context, properties);
                Assert.AreEqual("local-value", read["Local"].SerializedValue);
                Assert.AreEqual("roaming-value", read["Roaming"].SerializedValue);
            }
            finally
            {
                Provider.AppSettingsPathOverride = oldPath;
                Provider.ApplicationNameOverride = oldName;
                folder.Delete(true);
            }
        }

        [TestMethod]
        public void U3ProviderFallsBackWhenEnvironmentVariableIsMissing()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-settings-");
            var oldPath = Provider.AppSettingsPathOverride;
            var oldEnvironment = Environment.GetEnvironmentVariable("U3_APP_DATA_PATH");
            try
            {
                Provider.AppSettingsPathOverride = folder.FullName;
                Environment.SetEnvironmentVariable("U3_APP_DATA_PATH", null);
                Assert.AreEqual(folder.FullName, new U3SettingsProvider().GetAppSettingsPath());
            }
            finally
            {
                Environment.SetEnvironmentVariable("U3_APP_DATA_PATH", oldEnvironment);
                Provider.AppSettingsPathOverride = oldPath;
                folder.Delete(true);
            }
        }
    }
}
