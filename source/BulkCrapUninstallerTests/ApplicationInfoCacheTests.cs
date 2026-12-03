using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class ApplicationInfoCacheTests
    {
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
