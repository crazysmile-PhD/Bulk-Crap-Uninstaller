#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Properties;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("RefactorRegression")]
public sealed class ContendedPublicationTests
{
    private readonly DirectoryInfo _root = CleanupFixture.Create("bcu-publication-");
    private string Target => Path.Combine(_root.FullName, "target");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private void Publish(Action write, Action atRefusal)
    {
        using var reader = File.OpenRead(Target);
        var thread = Environment.CurrentManagedThreadId;
        Exception? failure = null;
        var refused = false;

        // Keep real Windows sharing semantics. The reader leaves exactly at the first
        // failed move, so cancellation and concurrent writes do not depend on timing.
        void Observe(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (refused || thread != Environment.CurrentManagedThreadId ||
                args.Exception is not (IOException or UnauthorizedAccessException) ||
                (args.Exception.HResult & 0xffff) is not (5 or 32 or 33)) return;
            refused = true;
            try { reader.Dispose(); atRefusal(); }
            catch (Exception error) when (ExternalFailure.Deployment(error)) { failure = error; }
        }

        AppDomain.CurrentDomain.FirstChanceException += Observe;
        try { write(); }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Observe;
            Assert.IsTrue(refused);
            Assert.IsNull(failure);
        }
    }

    private void Save(string value, CancellationToken token = default) =>
        CustomNotesManager.WriteToFile(Target, [new NoteEntry { CacheId = "id", Note = value }], token);

    [TestMethod]
    [TestCategory("BCU-84")]
    [DataRow(true)]
    [DataRow(false)]
    public void RetryRejectsSameLengthInPlaceChangesEvenWithRestoredTimestamps(bool restoreTimestamp)
    {
        Save("first");
        File.SetLastWriteTimeUtc(Target, DateTime.UtcNow.AddHours(-1));
        var stamp = File.GetLastWriteTimeUtc(Target);
        var before = FileSystemGuard.ReadIdentity(Target, false);
        var current = File.ReadAllText(Target).Replace("first", "newer", StringComparison.Ordinal);
        var denied = false;
        try
        {
            Publish(() => Save("pending"), () =>
            {
                File.WriteAllText(Target, current);
                if (restoreTimestamp) File.SetLastWriteTimeUtc(Target, stamp);
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { denied = true; }
        Assert.IsTrue(denied);
        if (restoreTimestamp) Assert.AreEqual(before, FileSystemGuard.ReadIdentity(Target, false));
        Assert.AreEqual("newer", new CustomNotesManager(Target).Load()["id"]);
        Assert.HasCount(1, _root.GetFiles());
    }

    [TestMethod]
    [TestCategory("BCU-91")]
    public void ReaderCannotKeepCancelledDraftOrMaskCancellation()
    {
        Save("original");
        using var cancel = new CancellationTokenSource();
        FileStream? hold = null;
        var blocked = false;
        try
        {
            var error = Assert.Throws<OperationCanceledException>(() => Publish(() => Save("draft", cancel.Token), () =>
            {
                var staged = _root.GetFiles().Single(x => x.FullName != Target);
                try { hold = File.OpenRead(staged.FullName); }
                catch (IOException) { blocked = true; }
                finally { cancel.Cancel(); }
            }));
            Assert.AreEqual(cancel.Token, error.CancellationToken);
        }
        finally { hold?.Dispose(); }
        Assert.IsTrue(blocked);
        Assert.AreEqual("original", new CustomNotesManager(Target).Load()["id"]);
        Assert.HasCount(1, _root.GetFiles());
    }

    [TestMethod]
    [TestCategory("BCU-91")]
    public void NeitherPublicationNorDiscardTouchesASubstitutedStagingFile()
    {
        Save("original");
        string? replaced = null;
        var moved = Path.Combine(_root.FullName, "other");
        Assert.Throws<IOException>(() => Publish(() => Save("draft"), () =>
        {
            replaced = _root.GetFiles().Single(x => x.FullName != Target).FullName;
            File.Move(replaced, moved);
            File.WriteAllText(replaced, "independent file");
        }));
        Assert.IsNotNull(replaced);
        Assert.AreEqual("independent file", File.ReadAllText(replaced));
        Assert.AreEqual("original", new CustomNotesManager(Target).Load()["id"]);
    }

    private sealed class InventorySource(ApplicationUninstallerEntry entry) : IIndependantUninstallerFactory
    {
        public string DisplayName => "Fixture";
        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback) => [entry];
    }

    [TestMethod]
    [TestCategory("BCU-110")]
    public void CancellationAtFinalDiscoveryReportPreservesThePreviousCache()
    {
        var previous = new ApplicationUninstallerEntry { CacheIdOverride = "old" };
        var incoming = new ApplicationUninstallerEntry { CacheIdOverride = "new", DisplayName = "Fixture" };
        var cache = new ApplicationUninstallerFactoryCache(Target);
        cache.Save([previous]);
        var original = File.ReadAllBytes(Target);
        using var cancel = new CancellationTokenSource();
        void Report(ListGenerationProgress stage)
        {
            if (stage.Message == Localisation.Progress_Startup && stage.Inner is { CurrentCount: 1, TotalCount: 1 })
                cancel.Cancel();
        }

        var options = new ApplicationDiscoveryOptions
        {
            AppInfoCache = cache, LoadIcons = false, ScanRegistry = false, ScanDrives = false, StartupSources = []
        };
        Assert.Throws<OperationCanceledException>(() => ApplicationUninstallerFactory.GetUninstallerEntries(
            Report, options, [new InventorySource(incoming)], error => throw error, cancel.Token));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(Target));
        Assert.IsTrue(cache.TryApply(previous));
        Assert.IsFalse(cache.TryApply(incoming));
    }

    [TestMethod]
    [TestCategory("BCU-110")]
    [DataRow(true)]
    [DataRow(false)]
    public void FullDiscoveryPublishesOnlyAnAcceptedCacheReplacement(bool stop)
    {
        var cache = new ApplicationUninstallerFactoryCache(Target);
        var original = new ApplicationUninstallerEntry { CacheIdOverride = "old" };
        var incoming = new ApplicationUninstallerEntry { CacheIdOverride = "new", DisplayName = "Fixture" };
        cache.Save([original]);
        using var cancel = new CancellationTokenSource();
        var options = new ApplicationDiscoveryOptions
        {
            AppInfoCache = cache, LoadIcons = false, ScanRegistry = false, ScanDrives = false, StartupSources = []
        };
        void Update() => Publish(() => ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options,
            [new InventorySource(incoming)], e => throw e, cancel.Token), () => { if (stop) cancel.Cancel(); });

        if (stop) Assert.AreEqual(cancel.Token, Assert.Throws<OperationCanceledException>(Update).CancellationToken);
        else Update();

        var reopened = new ApplicationUninstallerFactoryCache(Target);
        reopened.Read();
        foreach (var source in new[] { cache, reopened })
        {
            Assert.AreEqual(stop, source.TryApply(original));
            Assert.AreEqual(!stop, source.TryApply(incoming));
        }
        Assert.HasCount(1, _root.GetFiles());
    }

    [TestMethod]
    [TestCategory("BCU-92")]
    [DataRow(true)]
    [DataRow(false)]
    public void CancelledMeasurementCannotReappearInMemoryOrAfterReload(bool stop)
    {
        ApplicationUninstallerEntry Row() => new() { CacheIdOverride = "fixture", InstallLocation = _root.FullName };
        var cache = new ApplicationUninstallerFactoryCache(Target);
        var row = Row();
        cache.Save([row]);
        var key = CacheKey.For(row)!.Value;
        using var cancel = new CancellationTokenSource();
        void Update() => Publish(() => cache.SaveMeasuredSizes(new() { [key] = 456 }, cancel.Token),
            () => { if (stop) cancel.Cancel(); });
        if (stop) Assert.Throws<OperationCanceledException>(Update);
        else Update();

        var reopened = new ApplicationUninstallerFactoryCache(Target);
        reopened.Read();
        foreach (var source in new[] { cache, reopened })
        {
            var current = Row();
            Assert.IsTrue(source.TryApply(current));
            Assert.AreEqual(stop ? 0L : 456L, current.EstimatedSize.GetKbSize());
        }
        Assert.HasCount(1, _root.GetFiles());
    }
}
