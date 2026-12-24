using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class ApplicationInfoCacheTests
    {
        [TestMethod]
        public void LoadingAnOldCacheDropsOnlyWindowsUpdateEntries()
        {
            using var folder = new CacheFolder();
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            var keep = CreateEntry("WindowsUpdate");
            keep.UninstallerKind = UninstallerType.StoreApp;
            var removed = CreateEntry("obsolete");
            removed.UninstallerKind = UninstallerType.WindowsFeature;
            cache.TryCacheItem(keep);
            cache.TryCacheItem(removed);
            cache.Save();

            const string retired = "<UninstallerKind>WindowsUpdate</UninstallerKind>";
            var original = File.ReadAllText(folder.FilePath);
            var legacy = original.Replace("<UninstallerKind>WindowsFeature</UninstallerKind>", retired, StringComparison.Ordinal);
            StringAssert.Contains(legacy, retired, StringComparison.Ordinal);
            File.WriteAllText(folder.FilePath, legacy);

            var loaded = new ApplicationUninstallerFactoryCache(folder.FilePath);
            loaded.Read();
            var retained = loaded.TryGetCachedItem(keep);
            Assert.IsNotNull(retained);
            Assert.AreEqual(keep.DisplayName, retained.DisplayName);
            Assert.AreEqual(UninstallerType.StoreApp, retained.UninstallerKind);
            Assert.IsNull(loaded.TryGetCachedItem(removed));
            loaded.Save();
            Assert.IsFalse(File.ReadAllText(folder.FilePath).Contains(retired, StringComparison.Ordinal));
        }

        [TestMethod]
        public void CacheSessionsHaveIndependentLifetimes()
        {
            using var firstFolder = new CacheFolder();
            using var secondFolder = new CacheFolder();
            var first = new ApplicationInfoCacheSession(firstFolder.FilePath) { Enabled = true };
            var second = new ApplicationInfoCacheSession(secondFolder.FilePath) { Enabled = true };
            var firstSnapshot = first.Capture();
            var secondSnapshot = second.Capture();
            var entry = CreateEntry("independent");
            firstSnapshot.TryCacheItem(entry);
            secondSnapshot.TryCacheItem(entry);
            firstSnapshot.Save();
            secondSnapshot.Save();

            first.Enabled = false;
            firstSnapshot.TryCacheItem(entry);
            firstSnapshot.Save();

            Assert.IsNull(first.Capture());
            Assert.IsFalse(File.Exists(firstFolder.FilePath));
            Assert.IsTrue(File.Exists(secondFolder.FilePath));
            Assert.IsNotNull(secondSnapshot.TryGetCachedItem(entry));
            second.Enabled = false;
        }

        [TestMethod]
        public void ClearingAnEnabledSessionKeepsItEnabledAndRetiresOldSnapshots()
        {
            using var folder = new CacheFolder();
            var session = new ApplicationInfoCacheSession(folder.FilePath) { Enabled = true };
            var old = session.Capture();
            var entry = CreateEntry("before-clear");
            old.TryCacheItem(entry);
            old.Save();

            session.Clear();
            var current = session.Capture();
            old.TryCacheItem(entry);
            old.Save();

            Assert.IsTrue(session.Enabled);
            Assert.AreNotSame(old, current);
            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsNull(current.TryGetCachedItem(entry));
            current.TryCacheItem(CreateEntry("after-clear"));
            current.Save();
            Assert.IsTrue(File.Exists(folder.FilePath));
            session.Enabled = false;
        }

        [TestMethod]
        public void ClearingADisabledSessionRemovesTheStoredCache()
        {
            using var folder = new CacheFolder();
            File.WriteAllText(folder.FilePath, "old cache");
            var session = new ApplicationInfoCacheSession(folder.FilePath);

            session.Clear();

            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsFalse(session.Enabled);
        }

        [TestMethod]
        public void RetiredCacheCannotBeRecreatedByAnExistingScan()
        {
            using var folder = new CacheFolder();
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            var entry = CreateEntry("first");
            cache.TryCacheItem(entry);
            cache.Save();
            Assert.IsTrue(File.Exists(folder.FilePath));

            cache.RetireAndDelete();
            cache.TryCacheItem(CreateEntry("after-retirement"));
            cache.Save();

            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsNull(cache.TryGetCachedItem(entry));
        }

        [TestMethod]
        public void HandleBackedIconSurvivesCacheSaveAndReload()
        {
            using var folder = new CacheFolder();
            var entry = CreateEntry("icon");
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath) { SerializeIcons = true };
            using (var image = new Bitmap(32, 32))
            {
                using (var graphics = Graphics.FromImage(image)) graphics.Clear(Color.Coral);
                using var icon = DrawingTools.CreateOwnedIconFromHandle(image.GetHicon());
                entry.IconBitmap = icon;
                cache.TryCacheItem(entry);
                cache.Save();
            }

            var reader = new ApplicationUninstallerFactoryCache(folder.FilePath) { SerializeIcons = true };
            reader.Read();
            using var restored = reader.TryGetCachedItem(CreateEntry("icon"))?.GetIcon();
            Assert.IsNotNull(restored);
            using var pixels = restored.ToBitmap();
            Assert.AreEqual(new Size(32, 32), pixels.Size);
            Assert.AreEqual(Color.Coral.ToArgb(), pixels.GetPixel(16, 16).ToArgb());
        }

        [TestMethod]
        public void ExplicitDeleteKeepsAnActiveCacheReusable()
        {
            using var folder = new CacheFolder();
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            cache.TryCacheItem(CreateEntry("old"));
            cache.Save();
            cache.Delete();
            Assert.IsFalse(File.Exists(folder.FilePath));

            var replacement = CreateEntry("new");
            cache.TryCacheItem(replacement);
            cache.Save();
            var reloaded = new ApplicationUninstallerFactoryCache(folder.FilePath);
            reloaded.Read();

            Assert.IsNotNull(reloaded.TryGetCachedItem(replacement));
            Assert.IsNull(reloaded.TryGetCachedItem(CreateEntry("old")));
        }

        [TestMethod]
        public void RetirementIsSafeWhenWritersAreStillRunning()
        {
            using var folder = new CacheFolder();
            using var start = new ManualResetEventSlim(false);
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            var writers = Enumerable.Range(0, 6).Select(worker => Task.Run(() =>
            {
                start.Wait();
                for (var i = 0; i < 20; i++) cache.TryCacheItem(CreateEntry($"{worker}-{i}"));
                cache.Save();
            })).ToArray();

            start.Set();
            cache.RetireAndDelete();
            Task.WaitAll(writers);

            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsNull(cache.TryGetCachedItem(CreateEntry("0-0")));
        }

        private static ApplicationUninstallerEntry CreateEntry(string id) => new()
        {
            RatingId = "cache-test-" + id,
            DisplayName = "Cache test " + id
        };

        private sealed class CacheFolder : IDisposable
        {
            private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bcu-cache-tests-");
            public string FilePath => Path.Combine(_directory.FullName, "cache.xml");
            public void Dispose()
            {
                File.Delete(FilePath);
                _directory.Delete();
            }
        }
    }
}
