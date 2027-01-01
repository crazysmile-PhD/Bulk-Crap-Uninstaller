#nullable enable
using System;
using System.Configuration;
using System.IO;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Klocman.WindowsInstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Provider = Klocman.Binding.Settings.PortableSettingsProvider;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [DoNotParallelize]
    public sealed class PortableSettingsProviderTests
    {
        private const string Filename = "test.settings";
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-settings-");
        private string SettingsFile => Path.Combine(_folder.FullName, Filename);

        [TestCleanup]
        public void DeleteSettingsFolder() => _folder.Delete(true);

        [TestMethod]
        public void OnlyAnExactInstallLocationIdentifiesAnInstalledCopy()
        {
            const string directory = @"C:\Program Files\BCUninstaller";
            var installed = Path.Combine(directory, "BCUninstaller.exe");
            Assert.IsTrue(BcuInstallation.Matches(@"c:\PROGRAM files\bcuninstaller\", installed));
            Assert.IsFalse(BcuInstallation.Matches(@"C:\Program Files", installed));
            Assert.IsFalse(BcuInstallation.Matches(directory + @"\Portable", installed));
            Assert.IsFalse(BcuInstallation.Matches(directory + ".old", installed));
            Assert.IsFalse(BcuInstallation.Matches(directory, installed + ".old"));
            Assert.IsFalse(BcuInstallation.Matches(directory, Path.Combine(directory, "BCU-console.exe")));
        }

        [TestMethod]
        public void ApplicationSettingsDoNotGenerateAnIdentityOrEnableTelemetry()
        {
            var properties = BulkCrapUninstaller.Properties.Settings.Default.Properties;
            Assert.IsNull(properties["MiscUserId"]);
            Assert.IsNull(properties["MiscSendStatistics"]);
            Assert.IsNull(properties["MiscRatingCacheDate"]);
        }

        [TestMethod]
        public void MachineAndRoamingValuesRoundTrip()
        {
            var oldPath = Provider.AppSettingsPathOverride;
            var oldName = Provider.ApplicationNameOverride;
            try
            {
                Provider.AppSettingsPathOverride = _folder.FullName;
                Provider.ApplicationNameOverride = "test";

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
        [DataRow("<WrongRoot />")]
        [DataRow("<Settings xmlns='urn:other' />")]
        [DataRow("<Settings><Theme>broken")]
        public void BrokenSettingsAreNotDeletedOnLoadOrOverwrittenByAnAutomaticSave(string invalid)
        {
            var provider = new FolderSettingsProvider(_folder.FullName);
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string), DefaultValue = "light" };
            File.WriteAllText(SettingsFile, invalid);
            Assert.AreEqual("light", provider.Read(theme));
            Assert.Throws<XmlException>(() => provider.Save(theme, "new"));
            Assert.AreEqual(invalid, File.ReadAllText(SettingsFile));
        }

        [TestMethod]
        public void SettingsDoNotUseExternalDocumentDefinitions()
        {
            var provider = new FolderSettingsProvider(_folder.FullName);
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string), DefaultValue = "light" };
            theme.Attributes.Add(typeof(SettingsManageabilityAttribute), new SettingsManageabilityAttribute(SettingsManageability.Roaming));
            File.WriteAllText(SettingsFile, "<!DOCTYPE Settings [<!ENTITY value 'hidden'>]><Settings><Theme>&value;</Theme></Settings>");
            Assert.AreEqual("light", provider.Read(theme));
            Assert.Throws<XmlException>(() => provider.Save(theme, "new"));
        }

        [TestMethod]
        public void FailedSavePreservesLastGoodSettingsAndAllowsRetry()
        {
            var provider = new FolderSettingsProvider(_folder.FullName);
            var theme = new SettingsProperty("Theme") { PropertyType = typeof(string) };

            provider.Save(theme, "dark");
            var original = File.ReadAllBytes(SettingsFile);
            Assert.Throws<ArgumentException>(() => provider.Save(theme, "invalid\uD800"));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile));

            using (File.Open(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    provider.Save(theme, "blocked");
                    Assert.Fail("Replacing a file opened without delete sharing should fail.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Assert.IsTrue((ex.HResult & 0xffff) is 5 or 32 or 33, ex.Message);
                }
            }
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

        [SettingsProvider(typeof(Provider))]
        private sealed class UserSettings : ApplicationSettingsBase
        {
            [UserScopedSetting, DefaultSettingValue("default")]
            public string Theme { get => (string)this[nameof(Theme)]; set => this[nameof(Theme)] = value; }

            [UserScopedSetting, DefaultSettingValue("initial"), SettingsManageability(SettingsManageability.Roaming)]
            public string WindowData { get => (string)this[nameof(WindowData)]; set => this[nameof(WindowData)] = value; }

            [UserScopedSetting, DefaultSettingValue("0, 0")]
            public System.Drawing.Point Position
            {
                get => (System.Drawing.Point)this[nameof(Position)];
                set => this[nameof(Position)] = value;
            }
        }

        private void WithLockedSettings(Action<UserSettings> verify)
        {
            var oldPath = Provider.AppSettingsPathOverride;
            var oldName = Provider.ApplicationNameOverride;
            try
            {
                Provider.AppSettingsPathOverride = _folder.FullName;
                Provider.ApplicationNameOverride = "test";
                new UserSettings { Theme = "saved", WindowData = "roaming", Position = new(4, 9) }.Save();
                var session = new UserSettings();
                using (File.Open(SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.AreEqual("default", session.Theme);
                    Assert.AreEqual("initial", session.WindowData);
                    Assert.AreEqual(System.Drawing.Point.Empty, session.Position);
                }
                verify(session);
            }
            finally
            {
                Provider.AppSettingsPathOverride = oldPath;
                Provider.ApplicationNameOverride = oldName;
            }
        }

        [TestMethod]
        [TestCategory("P1Regression")]
        public void ATransientReadFailureCannotOverwriteUntouchedSettingsOnSave() => WithLockedSettings(session =>
        {
            session.WindowData = "last position";
            session.Save();
            var read = new UserSettings();
            Assert.AreEqual("last position", read.WindowData);
            Assert.AreEqual("saved", read.Theme);
            Assert.AreEqual(new System.Drawing.Point(4, 9), read.Position);

            session.Save();
            Assert.AreEqual("saved", new UserSettings().Theme);
            session.Theme = "edited";
            session.Save();
            Assert.AreEqual("edited", new UserSettings().Theme);
            session.Theme = "default";
            session.Save();
            Assert.AreEqual("default", new UserSettings().Theme);
        });

        [TestMethod]
        [TestCategory("P1Regression")]
        public void SavingFallbacksAloneDoesNotRewriteTheRecoveredDocument() => WithLockedSettings(session =>
        {
            var bytes = File.ReadAllBytes(SettingsFile);
            session.Save();
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(SettingsFile));
            session.Reload();
            Assert.AreEqual("saved", session.Theme);
            Assert.AreEqual("roaming", session.WindowData);
            Assert.AreEqual(new System.Drawing.Point(4, 9), session.Position);
        });

        [TestMethod]
        [TestCategory("P1Regression")]
        public void FallbackEditsSurviveASecondReadFailureAndRetry() => WithLockedSettings(session =>
        {
            var original = File.ReadAllBytes(SettingsFile);
            session.Theme = "edited";
            session.Position = new(12, 17);
            using (File.Open(SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.Throws<IOException>(session.Save);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile));
            session.Save();
            var read = new UserSettings();
            Assert.AreEqual("edited", read.Theme);
            Assert.AreEqual("roaming", read.WindowData);
            Assert.AreEqual(new System.Drawing.Point(12, 17), read.Position);
        });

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
