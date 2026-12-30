#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Forms;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-25")]
public sealed class SteamIdentityTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void RepeatedIdsAcrossLibrariesOfferOnlyOneHandoff(bool bothExist, bool reverse)
    {
        var root = Directory.CreateTempSubdirectory("bcu-libraries-");
        try
        {
            SteamApplicationInfo Make(string library, int id, bool exists)
            {
                var apps = root.CreateSubdirectory(Path.Combine(library, "steamapps"));
                var manifest = new FileInfo(Path.Combine(apps.FullName, $"appmanifest_{id}.acf"));
                File.WriteAllText(manifest.FullName, "\"name\" \"Same title\"\n\"installdir\" \"Example\"\n\"SizeOnDisk\" \"2048\"");
                if (exists) apps.CreateSubdirectory(Path.Combine("common", "Example"));
                return SteamApplicationInfo.FromParams(id, manifest, apps, Path.Combine(root.FullName, "Steam.exe"));
            }
            var old = Make("old", 11, bothExist);
            var current = Make("current", 11, true);
            var other = Make("other", 12, true);
            var items = new[] { old, current, other };
            if (reverse) Array.Reverse(items);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            HelperRecordWriter.WriteAll(output, items);
            var games = SteamFactory.ReadEntries(root.FullName, () => DiscoveryHelper.ParseRecords(output.ToString()))
                .Where(x => x.UninstallerKind == UninstallerType.Steam).ToArray();
            Assert.HasCount(2, games);
            output.GetStringBuilder().Clear();
            HelperRecordWriter.WriteAll(output, SteamApplicationInfo.UniqueApps(items));
            Assert.HasCount(2, DiscoveryHelper.ParseRecords(output.ToString()).ToArray());
            var roundTrip = SteamFactory.ReadEntries(root.FullName, () => DiscoveryHelper.ParseRecords(output.ToString()))
                .Single(x => x.RatingId == "Steam App 11");
            var selected = games.Single(x => x.RatingId == "Steam App 11");
            Assert.AreEqual(selected.DisplayName, roundTrip.DisplayName);
            Assert.AreEqual(selected.InstallLocation, roundTrip.InstallLocation);
            if (bothExist)
            {
                Assert.IsTrue(string.IsNullOrEmpty(selected.InstallLocation));
                Assert.AreNotEqual("Same title", selected.DisplayName);
                Assert.IsEmpty(new SteamFactory().FindJunk(selected));
            }
            else Assert.AreEqual(current.InstallDirectory, selected.InstallLocation);
            Assert.AreEqual(other.InstallDirectory, games.Single(x => x.RatingId == "Steam App 12").InstallLocation);

            using var wizard = new UninstallConfirmation();
            wizard.SetEntries(games, false, false, true, false);
            var launches = 0;
            foreach (var choice in wizard.Selected)
            {
                if (!SteamFactory.TryGetAppId(choice.UninstallerEntry.RatingId, out var id) || id != 11) continue;
                SteamUninstaller.Handoff((int)id, "fixture", start =>
                {
                    Assert.AreEqual("steam://uninstall/11", start.ArgumentList.Single());
                    launches++;
                });
            }
            Assert.AreEqual(1, launches);
        }
        finally { root.Delete(true); }
    }
}
