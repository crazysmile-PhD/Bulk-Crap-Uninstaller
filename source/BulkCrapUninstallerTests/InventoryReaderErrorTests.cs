#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-22")]
public sealed class InventoryReaderErrorTests
{
    private static Action Take(BlockingCollection<Action> queue)
    {
        Assert.IsTrue(queue.TryTake(out var action, TimeSpan.FromSeconds(10)));
        Assert.IsNotNull(action);
        return action;
    }

    [TestMethod]
    [DataRow("stop")]
    [DataRow("dispose")]
    [DataRow("empty")]
    [DataRow("replace")]
    [DataRow("current")]
    public void OnlyTheCurrentRequestCanRaiseAnAlreadyQueuedError(string transition)
    {
        using var queue = new BlockingCollection<Action>();
        using var reader = new InventoryReader<int>("fixture", queue.Add);
        var error = new IOException("stale");
        var reports = 0;
        reader.Scan([new App()], _ => _ => throw error, (_, _) => Assert.Fail());
        var original = Take(queue);
        switch (transition)
        {
            case "stop": reader.Stop(); break;
            case "dispose": reader.Dispose(); break;
            case "empty": reader.Scan([], _ => _ => 0, (_, _) => reports++); break;
            case "replace": reader.Scan([new App()], _ => _ => 1, (_, _) => reports++); break;
            case "current":
                Assert.AreSame(error, Assert.ThrowsExactly<IOException>(original));
                return;
        }
        var next = transition is "empty" or "replace" ? Take(queue) : null;
        original();
        next?.Invoke();
        Assert.AreEqual(next == null ? 0 : 1, reports);
    }

    [TestMethod]
    public void AWorkerFailingAfterReplacementDoesNotEvenPostTheError()
    {
        using var queue = new BlockingCollection<Action>();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var reader = new InventoryReader<int>("fixture", queue.Add);
        reader.Scan([new App()], _ => _ =>
        {
            started.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            throw new IOException("obsolete");
        }, (_, _) => Assert.Fail());
        var reports = 0;
        try
        {
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(10)));
            reader.Scan([new App()], _ => _ => 1, (_, _) => reports++);
        }
        finally { release.Set(); }
        Take(queue)();
        Assert.AreEqual(1, reports);
        Assert.AreEqual(0, queue.Count);
    }
}
