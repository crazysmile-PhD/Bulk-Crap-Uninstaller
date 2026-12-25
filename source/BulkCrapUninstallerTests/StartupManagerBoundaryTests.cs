using System.Globalization;
using System.Linq;
using System.Resources;
using BulkCrapUninstaller.Forms;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class StartupManagerBoundaryTests
    {
        [TestMethod]
        public void CoreDoesNotReferenceTheListViewUiAssembly()
        {
            var referencedNames = typeof(ApplicationUninstallerEntry).Assembly.GetReferencedAssemblies();
            Assert.IsFalse(referencedNames.Any(x => x.Name is "ObjectListView" or "ModelList"));
            Assert.IsFalse(referencedNames.Any(x => x.Name == "System.Windows.Forms"));
            Assert.AreEqual("BCUninstaller", typeof(StartupManagerWindow).Assembly.GetName().Name);
        }

        [TestMethod]
        public void StartupManagerStringsRemainAvailableInEveryShippedLanguage()
        {
            var resources = new ResourceManager(typeof(StartupManagerWindow));
            var languages = new[] { "", "ar", "cs", "de", "el", "es", "fr", "hu", "it", "ja", "ko",
                "nl", "pl", "pt-BR", "pt", "ru", "sl", "sv", "tr", "uk", "vi", "zh-Hans", "zh-Hant" };
            var keys = new[] { "Error_InvalidPath", "StartupManager_Loading", "StartupManager_Message_Delete_Details",
                "StartupManager_Message_Delete_Header", "StartupManager_Message_Delete_Title" };

            foreach (var language in languages)
            {
                var culture = language.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
                var set = resources.GetResourceSet(culture, true, false);
                Assert.IsNotNull(set, $"Missing resource set: {language}");
                foreach (var key in keys)
                    Assert.IsFalse(string.IsNullOrEmpty(set.GetString(key)), $"Missing {key}: {language}");
            }

            Assert.AreEqual("無效路徑", resources.GetString("Error_InvalidPath", CultureInfo.GetCultureInfo("zh-Hant")));
            Assert.AreEqual("読み込み中...", resources.GetString("StartupManager_Loading", CultureInfo.GetCultureInfo("ja")));
        }

        [TestMethod]
        public void OptionalIconExtractionSkipsMissingPaths()
        {
            Assert.IsNull(DrawingTools.TryExtractAssociatedIcon(null));
            Assert.IsNull(DrawingTools.TryExtractAssociatedIcon(string.Empty));
        }

        [TestMethod]
        public void ExpectedUninstallErrorsKeepTheirErrorReportingMarker()
        {
            Assert.IsInstanceOfType<NotSendableException>(new NoWayToUninstallException());
        }

        [TestMethod]
        public void StartupManagerMenuIconsAreEmbeddedInTheDesktopApplication()
        {
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.folderopen);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.pagecopy);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.link);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.app);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.page_duplicate);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.arrow_right);
        }
    }
}
