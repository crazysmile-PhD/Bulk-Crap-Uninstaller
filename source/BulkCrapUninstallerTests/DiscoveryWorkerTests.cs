using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
public sealed class DiscoveryWorkerTests
{
    [TestMethod]
    public void WorkersKeepPartitionOrderAndReportEveryItemBeforeProcessing()
    {
        var items = Enumerable.Range(0, 31).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
        IList<string>[] buckets = [items[..20], Array.Empty<string>(), items[20..30], items[30..]];
        var announced = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        var reports = new ConcurrentQueue<ListGenerationProgress>();
        var activeReports = 0;

        var states = ThreadedWorkSpreader.Run(buckets, length => (Length: length, Items: new List<string>()),
            item => item, (item, state) =>
            {
                Assert.IsTrue(announced.ContainsKey(item));
                state.Items.Add(item);
            }, report =>
            {
                Assert.AreEqual(1, Interlocked.Increment(ref activeReports));
                Assert.IsTrue(announced.TryAdd(report.Message, true));
                reports.Enqueue(report);
                Interlocked.Decrement(ref activeReports);
            });

        CollectionAssert.AreEqual(new[] { 11, 9, 6, 4, 1 }, states.Select(x => x.Length).ToArray());
        CollectionAssert.AreEqual(states.Select(x => x.Length).ToArray(), states.Select(x => x.Items.Count).ToArray());
        CollectionAssert.AreEqual(items, states.SelectMany(x => x.Items).ToArray());
        CollectionAssert.AreEqual(Enumerable.Range(0, items.Length).ToArray(), reports.Select(x => x.CurrentCount).ToArray());
        Assert.IsTrue(reports.All(x => x.TotalCount == items.Length));
    }

    [TestMethod]
    public void CancelledReportStopsAllPartitionsAndPreservesTheException()
    {
        IList<string>[] buckets = [["one", "two"], ["three", "four"]];
        var cancelled = new OperationCanceledException();
        var reports = 0;
        var processed = 0;
        var error = Assert.Throws<OperationCanceledException>(() => ThreadedWorkSpreader.Run(buckets,
            length => length, item => item, (_, _) => Interlocked.Increment(ref processed), _ =>
            {
                Interlocked.Increment(ref reports);
                throw cancelled;
            }));

        Assert.AreSame(cancelled, error);
        Assert.AreEqual(1, reports);
        Assert.AreEqual(0, processed);
    }

    [TestMethod]
    public void NameLookupFailureIsReturnedToTheCaller()
    {
        var failure = new FormatException("Synthetic name lookup failure");
        IList<string>[] buckets = [["one"], ["two"]];
        var error = Assert.Throws<FormatException>(() => ThreadedWorkSpreader.Run(buckets,
            length => length, _ => throw failure, (_, _) => Assert.Fail("Unexpected work."),
            _ => Assert.Fail("Unexpected progress.")));

        Assert.AreSame(failure, error);
    }

    [TestMethod]
    public async Task ProcessingFailureWaitsForInFlightWorkBeforeReturning()
    {
        using var started = new ManualResetEventSlim();
        using var faulting = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var timeout = TimeSpan.FromSeconds(20);
        var finished = false;
        var processedPending = false;
        var failure = new InvalidOperationException("Synthetic worker failure");
        IList<string>[] buckets = [["in flight"], ["fails", "pending"]];

        var scan = Task.Run(() =>
        {
            var error = Assert.Throws<InvalidOperationException>(() => ThreadedWorkSpreader.Run(buckets,
                length => length, item => item, (item, _) =>
                {
                    switch (item)
                    {
                        case "in flight":
                            started.Set();
                            Assert.IsTrue(release.Wait(timeout));
                            Volatile.Write(ref finished, true);
                            break;
                        case "fails":
                            Assert.IsTrue(started.Wait(timeout));
                            faulting.Set();
                            throw failure;
                        default:
                            Volatile.Write(ref processedPending, true);
                            break;
                    }
                }, _ => { }));
            Assert.AreSame(failure, error);
            Assert.IsTrue(Volatile.Read(ref finished), "In-flight work outlived the call.");
            Assert.IsFalse(Volatile.Read(ref processedPending));
        });

        try
        {
            Assert.IsTrue(faulting.Wait(timeout));
            Assert.IsFalse(scan.IsCompleted);
        }
        finally
        {
            release.Set();
            await scan.WaitAsync(timeout).ConfigureAwait(false);
        }
    }
}
