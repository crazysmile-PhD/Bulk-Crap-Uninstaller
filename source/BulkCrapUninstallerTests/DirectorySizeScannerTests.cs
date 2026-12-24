#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Functions.ApplicationList;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DirectorySizeScannerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static ApplicationUninstallerEntry Example(string name) => new()
    {
        InstallLocation = @"C:\Apps\" + name, DisplayVersion = "1", DisplayName = name
    };

    [TestMethod]
    public void AReplacementCancelsAnInProgressWalkAndPublishesOnlyTheNewResult()
    {
        using var started = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var first = Example("Editor");
        var second = Example("Editor");
        var visits = 0;
        var cancelled = false;
        var applied = new List<ApplicationUninstallerEntry>();
        using var sizes = new DirectorySizeScanner(static post => post(), (rows, left) =>
        {
            applied.AddRange(rows);
            if (left == 0) done.Set();
        }, (_, token) =>
        {
            if (++visits == 1)
            {
                started.Set();
                cancelled = token.WaitHandle.WaitOne(Timeout);
                token.ThrowIfCancellationRequested();
            }
            return new FileSize(42);
        });

        sizes.Scan([first, Example("Skipped")], null);
        Assert.IsTrue(started.Wait(Timeout));
        sizes.Scan([second, second], null);
        Assert.IsTrue(done.Wait(Timeout));
        Assert.IsTrue(cancelled);
        Assert.AreEqual(2, visits);
        Assert.AreEqual(default, first.EstimatedSize);
        Assert.AreEqual(42L, second.EstimatedSize.GetKbSize());
        Assert.AreSame(second, applied.Single());
    }

    [TestMethod]
    public void AQueuedEstimateCannotChangeANewVersionOrOverwriteAReportedSize()
    {
        using var queue = new BlockingCollection<Action>();
        var shown = 0;
        var complete = false;
        var visited = new List<string>();
        var changed = Example("Changed");
        var known = Example("Known");
        known.EstimatedSize = new FileSize(50);
        var replaced = Example("Updated");
        var estimated = Example("Missing");
        var guess = Example("Inferred");
        guess.InferInstallLocation(guess.InstallLocation);
        using var sizes = new DirectorySizeScanner(queue.Add, (rows, remaining) =>
        {
            shown += rows.Count;
            complete = remaining == 0;
        },
            (path, _) => { visited.Add(path); return new FileSize(25); });
        sizes.Scan([changed, known, replaced, estimated, guess], null);
        Assert.IsTrue(queue.TryTake(out var apply, Timeout));
        changed.DisplayVersion = "2";
        replaced.EstimatedSize = new FileSize(100);
        Assert.AreEqual(default, estimated.EstimatedSize);
        apply();
        while (!complete)
        {
            Assert.IsTrue(queue.TryTake(out apply, Timeout));
            apply();
        }
        Assert.AreEqual(1, shown);
        Assert.AreEqual(default, changed.EstimatedSize);
        Assert.AreEqual(50L, known.EstimatedSize.GetKbSize());
        Assert.AreEqual(100L, replaced.EstimatedSize.GetKbSize());
        Assert.AreEqual(25L, estimated.EstimatedSize.GetKbSize());
        CollectionAssert.AreEqual(new[] { changed.InstallLocation, replaced.InstallLocation, estimated.InstallLocation }, visited);
    }

    [TestMethod]
    public void StoppingBeforeRemovalInvalidatesAnAlreadyPostedMeasurement()
    {
        using var queue = new BlockingCollection<Action>();
        var app = Example("Editor");
        var calls = 0;
        using var sizes = new DirectorySizeScanner(queue.Add, (_, _) => calls++, (_, _) => new FileSize(10));
        sizes.Scan([app], null);
        Assert.IsTrue(queue.TryTake(out var apply, Timeout));
        sizes.Stop();
        apply();
        Assert.AreEqual(0, calls);
        Assert.AreEqual(default, app.EstimatedSize);
    }

    [TestMethod]
    public void BackgroundSizesOnlyFillMissingMetadataForTheSameLiveInventory()
    {
        var root = Directory.CreateTempSubdirectory("measure-bcu-");
        try
        {
            var path = Path.Combine(root.FullName, "cache.json");
            var cache = new ApplicationUninstallerFactoryCache(path);
            var prior = Example("OldVersion");
            var known = Example("Known");
            var missing = Example("Absent");
            var measured = new Dictionary<CacheKey, long>();
            foreach (var entry in new[] { prior, known, missing })
                measured.Add(CacheKey.For(entry)!.Value, 25);
            prior.DisplayVersion = "2";
            known.EstimatedSize = new FileSize(18);
            cache.Save([prior, known, missing]);
            var snapshot = File.ReadAllBytes(path);
            cache.SaveMeasuredSizes(measured, new CancellationToken(true));
            CollectionAssert.AreEqual(snapshot, File.ReadAllBytes(path));
            cache.SaveMeasuredSizes(measured, CancellationToken.None);
            var copy = new ApplicationUninstallerFactoryCache(path);
            copy.Read();
            known.EstimatedSize = default;
            Assert.IsTrue(copy.TryApply(prior));
            Assert.AreEqual(default, prior.EstimatedSize);
            Assert.IsTrue(copy.TryApply(known));
            Assert.AreEqual(18L, known.EstimatedSize.GetKbSize());
            Assert.IsTrue(copy.TryApply(missing));
            Assert.AreEqual(25L, missing.EstimatedSize.GetKbSize());

            cache.RetireAndDelete();
            cache.SaveMeasuredSizes(measured, CancellationToken.None);
            Assert.IsFalse(File.Exists(path));
        }
        finally { root.Delete(true); }
    }
}
