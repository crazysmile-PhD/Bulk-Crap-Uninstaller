using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BulkCrapUninstaller.Functions.Tools;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-74")]
public sealed class RestoreHandoffTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CompletedPointIsClosedOnceEvenWithLateCancellation(bool cancel)
    {
        var ended = new List<long>();
        using var restore = new SystemRestore(_ => 17, ended.Add, (_, _, work) =>
        {
            work(new LoadingProgress(CancellationToken.None));
            return cancel ? new OperationCanceledException() : null;
        });
        Assert.AreEqual(!cancel, restore.Begin(1));
        Assert.IsEmpty(ended);
        restore.Dispose();
        restore.Dispose();
        CollectionAssert.AreEqual(new long[] { 17 }, ended);
        Assert.Throws<InvalidOperationException>(() => restore.Begin(1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AWorkerThatOutlivesItsOwnerClosesOnlySuccessfulPoints(bool fail)
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ended = new List<long>();
        var completion = Task.CompletedTask;
        using var restore = new SystemRestore(_ =>
        {
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            if (fail) throw new IOException("Test failure");
            return 123;
        }, ended.Add, (_, _, work) =>
        {
            completion = Task.Run(() => work(new LoadingProgress(CancellationToken.None)));
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)));
            return new OperationCanceledException();
        });
        try
        {
            Assert.IsFalse(restore.Begin(1));
            restore.Dispose();
            Assert.IsEmpty(ended);
        }
        finally { release.Set(); }
        if (fail) await Assert.ThrowsExactlyAsync<IOException>(() => completion).ConfigureAwait(false);
        else await completion.ConfigureAwait(false);
        restore.Dispose();
        CollectionAssert.AreEqual(fail ? Array.Empty<long>() : new long[] { 123 }, ended);
    }

    [TestMethod]
    public void WorkCancelledBeforeEntryCannotCreateAPoint()
    {
        using var restore = new SystemRestore(_ => throw new AssertFailedException(), _ => Assert.Fail(),
            (_, _, work) => Assert.Throws<OperationCanceledException>(
                () => work(new LoadingProgress(new CancellationToken(true)))));
        Assert.IsFalse(restore.Begin(1));
    }
}
