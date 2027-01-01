#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Startup;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ConcurrentDiscoveryTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void LatestBufferedProgressIsDeliveredBeforeLiveProgress()
    {
        using var buffered = new ManualResetEventSlim();
        using var attached = new ManualResetEventSlim();
        var entries = new List<ApplicationUninstallerEntry>();
        using var scan = new ConcurrentApplicationFactory((report, stop) =>
        {
            report(new ListGenerationProgress(0, 3, "first"));
            var child = new ListGenerationProgress(0, 1, "buffered child");
            var current = new ListGenerationProgress(1, 3, "buffered") { Inner = child };
            report(current);
            current.Message = "changed after reporting";
            child.Message = "changed child";
            buffered.Set();
            if (!attached.Wait(Timeout, stop)) throw new TimeoutException();
            report(new ListGenerationProgress(2, 3, "live"));
            return entries;
        });

        Assert.IsTrue(buffered.Wait(Timeout));
        var parent = new ListGenerationProgress(1, 1, "independent sources");
        var messages = new List<(string, string?)>();
        var results = scan.GetResults(report =>
        {
            Assert.AreSame(parent, report);
            Assert.IsNotNull(report.Inner);
            messages.Add((report.Inner.Message, report.Inner.Inner?.Message));
            attached.Set();
        }, parent);

        Assert.AreSame(entries, results);
        CollectionAssert.AreEqual(new (string, string?)[] { ("buffered", "buffered child"), ("live", null) }, messages);
    }

    [TestMethod]
    public void UnhandledWorkerFailureReachesCaller()
    {
        var failure = new InvalidOperationException("source enumeration failed");
        using var scan = new ConcurrentApplicationFactory((_, _) => throw failure);

        var observed = Assert.Throws<InvalidOperationException>(() =>
            scan.GetResults(_ => { }, new ListGenerationProgress(1, 1, "independent sources")));

        Assert.AreSame(failure, observed);
    }

    [TestMethod]
    public async Task ForegroundFailureWaitsForIndependentScanAndRetainsOriginalException()
    {
        using var started = new ManualResetEventSlim();
        using var allowExit = new ManualResetEventSlim();
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var foregroundFailure = new InvalidOperationException("foreground failed");
        var owner = Task.Run(() =>
        {
            try
            {
                using var scan = new ConcurrentApplicationFactory((_, stop) =>
                {
                    using var registration = stop.Register(() => throw new IOException("cancellation callback failed"));
                    started.Set();
                    if (!stop.WaitHandle.WaitOne(Timeout)) throw new TimeoutException();
                    stopping.SetResult();
                    if (!allowExit.Wait(Timeout, CancellationToken.None)) throw new TimeoutException();
                    throw new IOException("worker failed while stopping");
                });
                if (!started.Wait(Timeout)) throw new TimeoutException();
                throw foregroundFailure;
            }
            catch (InvalidOperationException ex) when (ReferenceEquals(ex, foregroundFailure))
            {
                return ex;
            }
        });

        try
        {
            await stopping.Task.WaitAsync(Timeout).ConfigureAwait(false);
            Assert.IsFalse(owner.IsCompleted);
        }
        finally
        {
            allowExit.Set();
            await owner.WaitAsync(Timeout).ConfigureAwait(false);
        }
        Assert.AreSame(foregroundFailure, await owner.ConfigureAwait(false));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CallerProgressFailureSurvivesSourceErrorHandling(bool wrapFailure)
    {
        var failure = new IOException("progress failed");
        IOException? retryFailure = null;
        var nestedCalls = 0;
        var source = new DelegateSource(callback =>
        {
            try
            {
                callback(new ListGenerationProgress(0, 2, "child"));
            }
            catch (IOException ex)
            {
                try { callback(new ListGenerationProgress(1, 2, "retry")); }
                catch (IOException retry) { retryFailure = retry; }
                if (wrapFailure) throw new InvalidOperationException("source wrapper", ex);
            }
            return [];
        });
        var errors = new List<Exception>();

        var observed = Assert.Throws<IOException>(() => ApplicationUninstallerFactory.GetMiscUninstallerEntries(report =>
        {
            if (report.Inner == null) return;
            nestedCalls++;
            throw failure;
        }, [source], errors.Add));

        Assert.AreSame(failure, observed);
        Assert.AreSame(failure, retryFailure);
        Assert.AreEqual(1, nestedCalls);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void CancellingTheSourceAnnouncementDoesNotDispatchTheSource()
    {
        using var stop = new CancellationTokenSource();
        var started = false;
        var source = new DelegateSource(_ => { started = true; return []; });

        var observed = Assert.Throws<OperationCanceledException>(() =>
            ApplicationUninstallerFactory.GetMiscUninstallerEntries(_ => stop.Cancel(), [source], error => throw error,
                cancellationToken: stop.Token));

        Assert.AreEqual(stop.Token, observed.CancellationToken);
        Assert.IsFalse(started);
    }

    [TestMethod]
    public void CancellationStopsBeforeStartingAnotherSource()
    {
        using var stop = new CancellationTokenSource();
        var first = new DelegateSource(_ =>
        {
            stop.Cancel();
            return [];
        });
        var second = new DelegateSource(_ => throw new AssertFailedException("Unexpected source invocation"));
        var errors = new List<Exception>();

        var observed = Assert.Throws<OperationCanceledException>(() =>
            ApplicationUninstallerFactory.GetMiscUninstallerEntries(_ => { }, [first, second], errors.Add,
                cancellationToken: stop.Token));

        Assert.AreEqual(stop.Token, observed.CancellationToken);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    [TestCategory("BCU-110")]
    public void CancellationDuringStartupDiscoverySkipsLaterSources()
    {
        using var stop = new CancellationTokenSource();
        var started = 0;
        var options = new ApplicationDiscoveryOptions
        {
            ScanRegistry = false, ScanDrives = false, LoadIcons = false,
            StartupSources =
            [
                new StartupDiscoverySource("first", _ => { started++; stop.Cancel(); return []; }),
                new StartupDiscoverySource("second", _ => { started++; return []; })
            ]
        };

        var observed = Assert.Throws<OperationCanceledException>(() =>
            ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options, [], error => throw error, stop.Token));
        Assert.AreEqual(stop.Token, observed.CancellationToken);
        Assert.AreEqual(1, started);
    }

    [TestMethod]
    public void StartupSourceCancellationPropagatesThroughDiscovery()
    {
        var failure = new OperationCanceledException("startup scan cancelled");
        var errors = new List<Exception>();
        var options = new ApplicationDiscoveryOptions
        {
            ScanRegistry = false,
            ScanDrives = false,
            StartupSources = [new StartupDiscoverySource("test startup source", _ => throw failure)]
        };

        var observed = Assert.Throws<OperationCanceledException>(() =>
            ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options, [], errors.Add));

        Assert.AreSame(failure, observed);
        Assert.IsEmpty(errors);
    }

    private sealed class DelegateSource(
        Func<ListGenerationProgress.ListGenerationCallback, IList<ApplicationUninstallerEntry>> discover)
        : IIndependantUninstallerFactory
    {
        public string DisplayName => "test source";

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback)
            => discover(callback);
    }
}
