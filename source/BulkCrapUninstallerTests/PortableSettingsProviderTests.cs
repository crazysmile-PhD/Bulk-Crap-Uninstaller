#nullable enable
using System;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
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
        private const string Filename = "test.settings";
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-settings-");
        private string SettingsFile => Path.Combine(_folder.FullName, Filename);

        [TestCleanup]
        public void DeleteSettingsFolder() => _folder.Delete(true);

        [TestMethod]
        public void ApplicationSettingsDoNotGenerateAnIdentityOrEnableTelemetry()
        {
            var properties = BulkCrapUninstaller.Properties.Settings.Default.Properties;
            Assert.IsNull(properties["MiscUserId"]);
            Assert.IsNull(properties["MiscSendStatistics"]);
            Assert.IsNull(properties["MiscRatingCacheDate"]);
        }

        [TestMethod]
        public void InvalidSettingsRootIsReplacedAndValuesRoundTrip()
        {
            var oldPath = Provider.AppSettingsPathOverride;
            var oldName = Provider.ApplicationNameOverride;
            try
            {
                Provider.AppSettingsPathOverride = _folder.FullName;
                Provider.ApplicationNameOverride = "test";
                File.WriteAllText(SettingsFile, "<WrongRoot />");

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

                var saved = XElement.Load(SettingsFile);
                Assert.AreEqual("local-value", saved.Element(XmlConvert.EncodeName(Environment.MachineName))?.Element("Local")?.Value);
                Assert.AreEqual("roaming-value", saved.Element("Roaming")?.Value);
                var read = new Provider().GetPropertyValues(context, properties);
                Assert.AreEqual("local-value", read["Local"].SerializedValue);
                Assert.AreEqual("roaming-value", read["Roaming"].SerializedValue);
            }
            finally
            {
                Provider.AppSettingsPathOverride = oldPath;
                Provider.ApplicationNameOverride = oldName;
            }
        }

        [TestMethod]
        public void U3ProviderFallsBackWhenEnvironmentVariableIsMissing()
        {
            var oldPath = Provider.AppSettingsPathOverride;
            var oldEnvironment = Environment.GetEnvironmentVariable("U3_APP_DATA_PATH");
            try
            {
                Provider.AppSettingsPathOverride = _folder.FullName;
                Environment.SetEnvironmentVariable("U3_APP_DATA_PATH", null);
                Assert.AreEqual(_folder.FullName, new U3SettingsProvider().GetAppSettingsPath());
            }
            finally
            {
                Environment.SetEnvironmentVariable("U3_APP_DATA_PATH", oldEnvironment);
                Provider.AppSettingsPathOverride = oldPath;
            }
        }

        [TestMethod]
        public void FailedSavePreservesLastGoodSettingsAndAllowsRetry()
        {
            var provider = new FolderSettingsProvider(_folder.FullName);
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string) };

            provider.Save(theme, "dark");
            var original = File.ReadAllBytes(SettingsFile);
            provider.Save(theme, "invalid\uD800");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile));

            using (File.Open(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                provider.Save(theme, "blocked");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile));
            Assert.HasCount(1, _folder.GetFiles());
            Assert.AreEqual("dark", provider.Read(theme));

            provider.Save(theme, "light");
            Assert.AreEqual("light", new FolderSettingsProvider(_folder.FullName).Read(theme));
            Assert.HasCount(1, _folder.GetFiles());
        }

        [TestMethod]
        public void ReloadAndPartialSaveUseTheCurrentFile()
        {
            var provider = new FolderSettingsProvider(_folder.FullName);
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string), DefaultValue = "default" };
            theme.Attributes.Add(typeof(SettingsManageabilityAttribute), new SettingsManageabilityAttribute(SettingsManageability.Roaming));

            Assert.AreEqual("default", provider.Read(theme));
            File.WriteAllText(SettingsFile, "<Settings><Theme>dark</Theme></Settings>");
            Assert.AreEqual("dark", provider.Read(theme));

            File.WriteAllText(SettingsFile, "<Settings><Theme>dark</Theme><OtherPC><Folder>games</Folder></OtherPC></Settings>");
            provider.Save(theme, "light");
            var saved = XElement.Load(SettingsFile);
            Assert.AreEqual("light", saved.Element("Theme")?.Value);
            Assert.AreEqual("games", saved.Element("OtherPC")?.Element("Folder")?.Value);
        }

        [TestMethod]
        public void ConcurrentProviderSavesKeepBothSettings()
        {
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string) };
            var language = new SettingsProperty("Language") { PropertyType = typeof(string) };
            Parallel.Invoke(
                () => new FolderSettingsProvider(_folder.FullName).Save(theme, "dark"),
                () => new FolderSettingsProvider(_folder.FullName).Save(language, "en"));

            var provider = new FolderSettingsProvider(_folder.FullName);
            Assert.AreEqual("dark", provider.Read(theme));
            Assert.AreEqual("en", provider.Read(language));
        }

        private sealed class FolderSettingsProvider(string folder) : Provider
        {
            public override string GetAppSettingsPath() => folder;
            public override string GetAppSettingsFilename() => Filename;

            public void Save(SettingsProperty setting, string text) => SetPropertyValues(new SettingsContext(),
                new SettingsPropertyValueCollection { new SettingsPropertyValue(setting) { SerializedValue = text } });

            public object? Read(SettingsProperty setting) => GetPropertyValues(new SettingsContext(),
                new SettingsPropertyCollection { setting })[setting.Name].SerializedValue;
        }
    }
}
