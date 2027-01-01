using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-77")]
public sealed class RatingRefreshTests
{
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void ReenablingRatingsUsesOneFreshProjectionEvenAfterAReadFailure(bool grouped, bool failFirstRead)
    {
        var directory = Directory.CreateTempSubdirectory("bcu-rating-projection-");
        try
        {
            var seed = new UninstallerRatingManager(directory.FullName);
            seed.SetRatings(["a"], UninstallerRating.Good);
            seed.SetRatings(["b"], UninstallerRating.Bad);
            var a = new App { DisplayName = "Alpha", RatingId = "a" };
            var b = new App { DisplayName = "Beta", RatingId = "b" };
            using var list = RowActivationTests.CreateList(a, b);
            var rating = list.AllColumns[1];
            list.ShowGroups = grouped;
            list.Virtualize = true;
            list.Rows.Primary = rating;
            list.Rows.Direction = SortOrder.Ascending;
            var settings = new Settings { MiscUserRatings = false };
            var loads = 0;
            var errors = 0;
            var wrapper = new RatingManagerWrapper(load: () =>
            {
                if (++loads == 1 && failFirstRead) throw new IOException("Unavailable");
                return new UninstallerRatingManager(directory.FullName);
            }, report: _ => errors++);
            wrapper.BindRatingColumn(rating, list, settings.SettingBinder, this);
            settings.SettingBinder.SendUpdates(this);
            Assert.IsFalse(rating.IsVisible);
            Assert.AreEqual(!grouped, list.VirtualMode);
            var changes = 0;
            list.ViewChanged += (_, _) => changes++;
            settings.MiscUserRatings = true;
            Assert.AreEqual(1, changes);
            Assert.AreEqual(failFirstRead ? 1 : 0, errors);
            if (failFirstRead)
            {
                Assert.IsNull(rating.Value(a));
                Assert.AreEqual(grouped ? 1 : 0, list.Groups.Count);
                Assert.AreSame(a, list.Rows.Visible[0]);
                changes = 0;
                settings.SettingBinder.SendUpdates(this);
                Assert.AreEqual(1, changes);
            }

            Assert.IsTrue(rating.IsVisible);
            Assert.AreSame(b, list.Rows.Visible[0]);
            Assert.AreEqual(grouped ? 2 : 0, list.Groups.Count);
            Assert.AreEqual("★", list.Items[0].SubItems[rating.Index].Text);
            Assert.AreEqual("★★★", list.Items[1].SubItems[rating.Index].Text);
            var layout = list.SaveState();
            settings.MiscUserRatings = false;
            Assert.IsFalse(rating.IsVisible);
            Assert.IsNull(rating.Value(a));
            Assert.AreSame(a, list.Rows.Visible[0]);
            Assert.IsTrue(list.RestoreState(layout));
            Assert.IsFalse(rating.IsVisible);

            // The new store must be loaded before sorting the saved rating column.
            seed.SetRatings(["a"], UninstallerRating.Neutral);
            changes = 0;
            settings.MiscUserRatings = true;
            Assert.AreEqual(1, changes);
            Assert.AreEqual(failFirstRead ? 3 : 2, loads);
            Assert.AreSame(b, list.Rows.Visible[0]);
            Assert.AreEqual("★★", list.Items[1].SubItems[rating.Index].Text);
            Assert.AreEqual(grouped ? 2 : 0, list.Groups.Count);
            settings.SettingBinder.RemoveHandlers(this);
        }
        finally { directory.Delete(true); }
    }
}
