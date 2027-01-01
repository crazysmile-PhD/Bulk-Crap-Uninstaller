#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[DoNotParallelize]
[TestCategory("P1Regression")]
public sealed class RestoreDescriptionTests
{
    private const string Key = nameof(Localisable.MessageBoxes_GetSystemRestoreDescription);

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    public void EveryCompiledRestoreDescriptionFormatsTheRequestedCount(int count)
    {
        var file = typeof(MessageBoxes).Assembly.GetName().Name + ".resources.dll";
        var cultures = Directory.EnumerateDirectories(AppContext.BaseDirectory)
            .Where(folder => File.Exists(Path.Combine(folder, file)))
            .Select(folder => CultureInfo.GetCultureInfo(Path.GetFileName(folder)))
            .Prepend(CultureInfo.InvariantCulture).ToList();
        Assert.IsTrue(cultures.Any(culture => culture.Name == "el"), "Missing Greek satellite.");
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in cultures)
            {
                CultureInfo.CurrentUICulture = culture;
                var text = Localisable.ResourceManager.GetResourceSet(culture, true, false)?.GetString(Key);
                Assert.IsNotNull(text, culture.Name);
                var actual = MessageBoxes.GetSystemRestoreDescription(count);
                // Parse the resource itself so a runtime fallback cannot mask a broken translation.
                var format = CompositeFormat.Parse(text);
                Assert.AreEqual(1, format.MinimumArgumentCount, culture.Name);
                Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, format, count), actual, culture.Name);
                Assert.Contains(count.ToString(CultureInfo.CurrentCulture), actual, culture.Name);
            }
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [TestMethod]
    [DataRow("Broken {0)")]
    [DataRow("Wrong index {1}")]
    [DataRow("No count")]
    [DataRow(null)]
    public void BadTranslationsFallBackToTheNeutralDescription(string? text)
    {
        var neutral = Localisable.ResourceManager.GetString(Key, CultureInfo.InvariantCulture);
        Assert.IsNotNull(neutral);
        Assert.AreEqual(UiText.Format(neutral, 3), MessageBoxes.FormatRestoreDescription(text, 3));
    }
}
