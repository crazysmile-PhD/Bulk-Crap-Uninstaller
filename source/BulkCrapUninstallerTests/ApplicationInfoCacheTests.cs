using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klocman;
using Klocman.IO;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class ApplicationInfoCacheTests
    {
        [TestMethod]
        public void CacheCanOnlySupplyDisplayMetadataAndNeverCommandsOrDeletionTargets()
        {
            using var folder = new CacheFolder();
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            var saved = CreateEntry("example");
            saved.EstimatedSize = new FileSize(710);
            saved.UninstallerKind = UninstallerType.Nsis;
            saved.UninstallString = @"C:\Example\unsafe.exe";
            saved.QuietUninstallString = "unsafe /S";
            saved.ModifyPath = "unsafe /repair";
            saved.CustomNote = "private note";
            saved.BundleProviderKey = Guid.NewGuid();
            cache.Save([saved]);
            var serialized = File.ReadAllText(folder.FilePath);
            Assert.IsFalse(serialized.Contains("unsafe", StringComparison.Ordinal));
            Assert.IsFalse(serialized.Contains(saved.BundleProviderKey.ToString(), StringComparison.Ordinal));
            Assert.IsFalse(serialized.Contains("private note", StringComparison.Ordinal));

            var reader = new ApplicationUninstallerFactoryCache(folder.FilePath);
            reader.Read();
            var app = CreateEntry("example");
            Assert.IsTrue(reader.TryApply(app));
            Assert.AreEqual(710L, app.EstimatedSize.GetKbSize());
            Assert.AreEqual(UninstallerType.Unknown, app.UninstallerKind);
            Assert.IsFalse(app.UninstallPossible);
            Assert.IsFalse(app.QuietUninstallPossible);
            Assert.IsTrue(string.IsNullOrEmpty(app.ModifyPath));
            Assert.AreEqual(Guid.Empty, app.BundleProviderKey);
            app.EstimatedSize = new FileSize(20);
            Assert.IsTrue(reader.TryApply(app));
            Assert.AreEqual(20L, app.EstimatedSize.GetKbSize());
            app.DisplayVersion = "updated";
            Assert.IsFalse(reader.TryApply(app));
            app.DisplayVersion = saved.DisplayVersion;
            app.InstallLocation = @"C:\AnotherApp";
            Assert.IsFalse(reader.TryApply(app));
        }

        [TestMethod]
        public void DuplicatesAndRemovedInstallationsCannotSupplyMetadata()
        {
            using var folder = new CacheFolder();
            var cache = new ApplicationUninstallerFactoryCache(folder.FilePath);
            var app = CreateEntry("duplicate");
            cache.Save([app, CreateEntry("duplicate")]);
            Assert.IsFalse(cache.TryApply(app));
            cache.Save([app]);
            Assert.IsTrue(cache.TryApply(app));
            cache.Save([CreateEntry("new")]);
            Assert.IsFalse(cache.TryApply(app));
        }

        [TestMethod]
        public void AFailedWritePreservesTheOriginalFile()
        {
            using var folder = new CacheFolder();
            File.WriteAllText(folder.FilePath, "original");
            Assert.ThrowsExactly<IOException>(() => LocalFile.Replace(folder.FilePath, stream =>
            {
                stream.WriteByte(1);
                throw new IOException();
            }));
            Assert.AreEqual("original", File.ReadAllText(folder.FilePath));
            Assert.HasCount(1, Directory.GetFiles(Path.GetDirectoryName(folder.FilePath)!));
        }

        [TestMethod]
        public void CacheSessionsHaveIndependentLifetimes()
        {
            using var firstFolder = new CacheFolder();
            using var secondFolder = new CacheFolder();
            var first = new ApplicationInfoCacheSession(firstFolder.FilePath) { Enabled = true };
            var second = new ApplicationInfoCacheSession(secondFolder.FilePath) { Enabled = true };
            var firstSnapshot = first.Capture();
            Assert.IsNotNull(firstSnapshot);
            var secondSnapshot = second.Capture();
            Assert.IsNotNull(secondSnapshot);
            var entry = CreateEntry("independent");
            firstSnapshot.Save([entry]);
            secondSnapshot.Save([entry]);

            first.Enabled = false;
            firstSnapshot.Save([entry]);

            Assert.IsNull(first.Capture());
            Assert.IsFalse(File.Exists(firstFolder.FilePath));
            Assert.IsTrue(File.Exists(secondFolder.FilePath));
            Assert.IsTrue(secondSnapshot.TryApply(entry));
            second.Enabled = false;
        }

        [TestMethod]
        public void ClearingAnEnabledSessionKeepsItEnabledAndRetiresOldSnapshots()
        {
            using var folder = new CacheFolder();
            var session = new ApplicationInfoCacheSession(folder.FilePath) { Enabled = true };
            var old = session.Capture();
            Assert.IsNotNull(old);
            var entry = CreateEntry("before-clear");
            old.Save([entry]);

            session.Clear();
            var current = session.Capture();
            Assert.IsNotNull(current);
            old.Save([entry]);

            Assert.IsTrue(session.Enabled);
            Assert.AreNotSame(old, current);
            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsFalse(current.TryApply(entry));
            current.Save([CreateEntry("after-clear")]);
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
            cache.Save([entry]);
            Assert.IsTrue(File.Exists(folder.FilePath));

            cache.RetireAndDelete();
            cache.Save([CreateEntry("after-retirement")]);

            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsFalse(cache.TryApply(entry));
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
                cache.Save([entry]);
            }

            var reader = new ApplicationUninstallerFactoryCache(folder.FilePath) { SerializeIcons = true };
            reader.Read();
            var loaded = CreateEntry("icon");
            Assert.IsTrue(reader.TryApply(loaded));
            using var restored = loaded.IconBitmap;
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
            cache.Save([CreateEntry("old")]);
            cache.Delete();
            Assert.IsFalse(File.Exists(folder.FilePath));

            var replacement = CreateEntry("new");
            cache.Save([replacement]);
            var reloaded = new ApplicationUninstallerFactoryCache(folder.FilePath);
            reloaded.Read();

            Assert.IsTrue(reloaded.TryApply(replacement));
            Assert.IsFalse(reloaded.TryApply(CreateEntry("old")));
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
                for (var i = 0; i < 20; i++) cache.Save([CreateEntry($"{worker}-{i}")]);
            })).ToArray();

            start.Set();
            cache.RetireAndDelete();
            Task.WaitAll(writers);

            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsFalse(cache.TryApply(CreateEntry("0-0")));
        }

        [TestMethod]
        [TestCategory("P2Regression")]
        [TestCategory("BCU-23")]
        [DataRow(false)]
        [DataRow(true)]
        public void ReenableAfterFailedDeletionCannotReviveStaleData(bool retryWhileLocked)
        {
            using var folder = new CacheFolder();
            var session = new ApplicationInfoCacheSession(folder.FilePath) { Enabled = true };
            var old = session.Capture();
            Assert.IsNotNull(old);
            var stale = CreateEntry("before-disable");
            old.Save([stale]);
            using (File.Open(folder.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Throws<IOException>(() => session.Enabled = false);
                Assert.IsFalse(session.Enabled);
                Assert.IsNull(session.Capture());
                Assert.IsFalse(old.TryApply(stale));
                if (retryWhileLocked)
                {
                    Assert.Throws<IOException>(() => session.Enabled = true);
                    Assert.IsFalse(session.Enabled);
                }
            }
            session.Enabled = true;
            var fresh = session.Capture();
            Assert.IsNotNull(fresh);
            Assert.IsFalse(fresh.TryApply(stale));
            old.Save([stale]);
            Assert.IsFalse(File.Exists(folder.FilePath));
            var next = CreateEntry("after-disable");
            fresh.Save([next]);
            Assert.IsTrue(fresh.TryApply(next));
            Assert.IsFalse(fresh.TryApply(stale));
        }

        [TestMethod]
        [TestCategory("P2Regression")]
        [TestCategory("BCU-23")]
        public void StartingDisabledAlsoRetiresALeftoverFile()
        {
            using var folder = new CacheFolder();
            var saved = new ApplicationUninstallerFactoryCache(folder.FilePath);
            saved.Save([CreateEntry("old")]);
            var session = new ApplicationInfoCacheSession(folder.FilePath) { Enabled = false };
            session.Enabled = true;
            Assert.IsFalse(File.Exists(folder.FilePath));
            Assert.IsFalse(session.Capture()!.TryApply(CreateEntry("old")));
        }

        [TestMethod]
        [TestCategory("P2Regression")]
        [TestCategory("BCU-23")]
        public void FailedTransitionsAreReportedAndTheSettingFollowsTheSession()
        {
            using var folder = new CacheFolder();
            var session = new ApplicationInfoCacheSession(folder.FilePath) { Enabled = true };
            session.Capture()!.Save([CreateEntry("old")]);
            var settings = new BulkCrapUninstaller.Properties.Settings { CacheAppInfo = true };
            var errors = 0;
            settings.SettingBinder.Subscribe((_, _) => BulkCrapUninstaller.Program.ApplyCacheSetting(
                session, settings, e =>
                {
                    Assert.IsInstanceOfType<IOException>(e);
                    errors++;
                }), x => x.CacheAppInfo, this);
            using (File.Open(folder.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                settings.CacheAppInfo = false;
                Assert.IsFalse(session.Enabled);
                Assert.AreEqual(1, errors);
                settings.CacheAppInfo = true;
                Assert.IsFalse(settings.CacheAppInfo);
                Assert.IsFalse(session.Enabled);
                Assert.AreEqual(2, errors);
            }
            settings.CacheAppInfo = true;
            Assert.IsTrue(session.Enabled);
            Assert.AreEqual(2, errors);
            Assert.IsFalse(File.Exists(folder.FilePath));
        }

        private static ApplicationUninstallerEntry CreateEntry(string id) => new()
        {
            RatingId = "cache-test-" + id,
            DisplayName = "Cache test " + id
        };

        private sealed class CacheFolder : IDisposable
        {
            private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bcu-cache-tests-");
            public string FilePath => Path.Combine(_directory.FullName, "cache.json");
            public void Dispose()
            {
                File.Delete(FilePath);
                _directory.Delete();
            }
        }
    }
}
