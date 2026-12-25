using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class SteamCleanupTests
    {
        [TestMethod]
        public void FindsGameCacheAfterSteamRemovesGameDirectory()
        {
            var root = Path.Combine(Path.GetTempPath(), "bcu-steam-cache-" + Guid.NewGuid().ToString("N"));
            var appDir = Path.Combine(root, "steamapps", "common", "Example Game");
            var cache = Path.Combine(root, "steamapps", "shadercache", "42");
            Directory.CreateDirectory(cache);
            try
            {
                var entry = new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Steam,
                    RatingId = "Steam App 42", InstallLocation = appDir };
                var results = new SteamFactory().FindJunk(entry).OfType<FileSystemJunk>().ToArray();
                Assert.AreEqual(1, results.Length);
                Assert.AreEqual(cache, results[0].Path.FullName, true);
                entry.RatingId = "Steam App ../42";
                Assert.AreEqual(0, new SteamFactory().FindJunk(entry).Count());
                entry.RatingId = "Steam App 42";
                entry.InstallLocation = Path.Combine(root, "other", "common", "Example Game");
                Assert.AreEqual(0, new SteamFactory().FindJunk(entry).Count());
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
