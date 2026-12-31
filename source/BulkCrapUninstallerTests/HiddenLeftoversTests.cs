#nullable enable
using System;
using System.Globalization;
using System.IO;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-47")]
public sealed class HiddenLeftoversTests
{
    [TestMethod]
    [DataRow(0, false, false, false)]
    [DataRow(1, false, false, false)]
    [DataRow(2, false, false, false)]
    [DataRow(1, false, true, true)]
    [DataRow(1, true, false, true)]
    public void ManualReviewDistinguishesEmptyHiddenAndIncompleteScans(int lowCount,
        bool addVisible, bool incomplete, bool preview)
    {
        var root = Directory.CreateTempSubdirectory("bcu-hidden-");
        try
        {
            var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
            var snapshot = new InventorySnapshot([app], true);
            var review = new CleanupReview(snapshot, warn =>
            {
                if (incomplete) warn(new IOException("unreadable"));
                var rows = new FileSystemJunk[lowCount + (addVisible ? 1 : 0)];
                for (var i = 0; i < rows.Length; i++)
                {
                    var file = new FileInfo(Path.Combine(root.FullName, $"leftover{i}"));
                    file.Create().Dispose();
                    rows[i] = new FileSystemJunk(file, app, null);
                    if (i < lowCount) rows[i].Confidence.Add(-1);
                }
                return rows;
            });
            Assert.AreEqual(preview, review.ShouldPreview(false));
            Assert.AreEqual(!incomplete, review.CanDelete(snapshot));
            Assert.AreEqual(lowCount > 0 || addVisible, review.ShouldPreview(true));
            if (preview) return;
            var (message, details) = MessageBoxes.NoVisibleJunkText(review.Candidates.Count);
            if (lowCount == 0)
            {
                Assert.AreEqual(Localisable.MessageBoxes_NoJunkFoundInfo_Message, message);
                return;
            }
            Assert.AreNotEqual(Localisable.MessageBoxes_NoJunkFoundInfo_Message, message);
            Assert.AreNotEqual(Localisable.MessageBoxes_NoJunkFoundInfo_Details, details);
            Assert.Contains(lowCount.ToString(CultureInfo.CurrentCulture), message);
            Assert.IsFalse(string.IsNullOrWhiteSpace(details));
        }
        finally { root.Delete(true); }
    }
}
