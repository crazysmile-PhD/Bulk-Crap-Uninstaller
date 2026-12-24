using System;
using System.Globalization;
using System.Resources;
using BulkCrapUninstaller.Controls.Filtering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class FilteringUiBoundaryTests
    {
        [TestMethod]
        public void FilteringControlsAndIconsBelongToTheDesktopAssembly()
        {
            Assert.AreEqual("BCUninstaller", typeof(FilterEditor).Assembly.GetName().Name);
            Assert.AreEqual("BCUninstaller", typeof(UninstallListEditor).Assembly.GetName().Name);
            Assert.AreEqual("BCUninstaller", typeof(UninstallerIconGetter).Assembly.GetName().Name);
            Assert.IsNull(typeof(ApplicationUninstallerEntry).Assembly.GetType("UninstallTools.Controls.FilterEditor"));
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.filter_editor_add);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.filter_editor_minus);
            Assert.IsNotNull(BulkCrapUninstaller.Properties.Resources.folderopen);
        }

        [TestMethod]
        public void FilteringControlsRetainAllShippedTranslations()
        {
            var filterResources = new ResourceManager(typeof(FilterEditor));
            var listResources = new ResourceManager(typeof(UninstallListEditor));
            var languages = new[] { "", "ar", "cs", "de", "el", "es", "fr", "hu", "it", "ja", "ko", "nl",
                "pl", "pt-BR", "pt", "ru", "sl", "sv", "tr", "uk", "vi", "zh-Hans", "zh-Hant" };
            foreach (var language in languages)
            {
                var culture = language.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
                var filterSet = filterResources.GetResourceSet(culture, true, false);
                var listSet = listResources.GetResourceSet(culture, true, false);
                Assert.IsNotNull(filterSet, $"Missing filter resources for {language}");
                Assert.IsNotNull(listSet, $"Missing list resources for {language}");
                Assert.IsFalse(string.IsNullOrEmpty(filterSet.GetString("labelText.Text")), language);
                Assert.IsFalse(string.IsNullOrEmpty(listSet.GetString("groupBoxFilterList.Text")), language);
            }
            Assert.AreEqual("篩選器文字", filterResources.GetString("labelText.Text", CultureInfo.GetCultureInfo("zh-Hant")));
            Assert.AreEqual("篩選清單", listResources.GetString("groupBoxFilterList.Text", CultureInfo.GetCultureInfo("zh-Hant")));
        }

        [STATestMethod]
        public void ChangingSearchMethodUsesIdentityRegardlessOfTranslatedSortOrder()
        {
            using var editor = new FilterEditor();
            var condition = new FilterCondition("old");
            editor.TargetFilterCondition = condition;
            foreach (var method in Enum.GetValues<ComparisonMethod>())
            {
                editor.Search("target", method, nameof(ApplicationUninstallerEntry.Publisher), negate: true);
                Assert.AreEqual(method, condition.ComparisonMethod);
                Assert.IsTrue(condition.InvertResults);
                Assert.AreEqual(nameof(ApplicationUninstallerEntry.Publisher), condition.TargetPropertyId);
            }
            editor.Search(null, ComparisonMethod.Any);
            Assert.AreEqual(string.Empty, condition.FilterText);
            Assert.AreEqual(string.Empty, condition.TargetPropertyId);
            Assert.IsFalse(condition.InvertResults);
        }

        [STATestMethod]
        public void FilteringControlsCanEditAndMatchAnEntry()
        {
            using var editor = new FilterEditor();
            using var listEditor = new UninstallListEditor();
            var condition = new FilterCondition("old");
            editor.TargetFilterCondition = condition;
            editor.Search("Fictional", ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.DisplayName));
            var list = new UninstallList(new[] { new Filter("Test", false, condition) });
            listEditor.CurrentList = list;
            Assert.AreEqual("Fictional", condition.FilterText);
            Assert.AreEqual(nameof(ApplicationUninstallerEntry.DisplayName), condition.TargetPropertyId);
            Assert.AreEqual(true, list.TestEntry(new ApplicationUninstallerEntry { DisplayName = "Fictional product" }));
            Assert.AreEqual(false, list.TestEntry(new ApplicationUninstallerEntry { DisplayName = "Different product" }));
        }
    }
}
