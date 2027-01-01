#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P1Regression")]
public sealed class BatchCommandsTests
{
    private readonly Settings _settings = new()
    {
        AdvancedSimulate = false, ExternalEnable = true,
        ExternalPreCommands = "before", ExternalPostCommands = "after"
    };
    private readonly LoadingProgress _progress = new(CancellationToken.None);
    private readonly List<string> _recorded = [];

    private UninstallOptions Capture() => UninstallOptions.Capture(_settings, false, false);

    private BatchCommands Batch(UninstallOptions options) =>
        new(options, _settings, line => { _recorded.Add(line); return 0; });

    [TestMethod]
    public void PostCommandChangesCannotRunInTheAlreadyConfirmedBatch()
    {
        using var batch = Batch(Capture());
        Assert.IsTrue(batch.HasPreCommands);
        batch.RunPreCommands(_progress);
        _settings.ExternalPostCommands = "revised";
        _settings.ExternalEnable = false;
        batch.RunPostCommands(_progress);
        Assert.IsFalse(batch.HasPostCommands);
        CollectionAssert.AreEqual((string[])["before"], _recorded);
        _settings.ExternalEnable = true;
        using var next = Batch(Capture());
        next.RunPostCommands(_progress);
        CollectionAssert.AreEqual((string[])["before", "revised"], _recorded);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeSinceConfirmationCannotSupplyNewCommands(bool before)
    {
        var options = Capture();
        if (before) _settings.ExternalPreCommands = "updated";
        else _settings.ExternalPostCommands = "updated";
        using var batch = Batch(options);
        batch.RunPreCommands(_progress);
        batch.RunPostCommands(_progress);
        CollectionAssert.AreEqual((string[])[before ? "after" : "before"], _recorded);
    }

    [TestMethod]
    public void RevocationAppliesUntilTheNextBatchEvenWhenReenabled()
    {
        using var batch = Batch(Capture());
        _settings.ExternalEnable = false;
        _settings.ExternalEnable = true;
        batch.RunPostCommands(_progress);
        Assert.IsEmpty(_recorded);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void DisabledOrSimulatedBatchesNeverAcquireCommandsLater(bool simulate, bool enabled)
    {
        _settings.AdvancedSimulate = simulate;
        _settings.ExternalEnable = enabled;
        using var batch = Batch(Capture());
        _settings.AdvancedSimulate = false;
        _settings.ExternalEnable = true;
        batch.RunPreCommands(_progress);
        batch.RunPostCommands(_progress);
        Assert.IsEmpty(_recorded);
    }

    [TestMethod]
    public void DisablingBetweenLinesStopsAllRemainingCommands()
    {
        _settings.ExternalPreCommands = "first\r\nsecond";
        using var batch = new BatchCommands(Capture(), _settings, line =>
        {
            _recorded.Add(line);
            _settings.ExternalEnable = false;
            return 0;
        });
        batch.RunPreCommands(_progress);
        batch.RunPostCommands(_progress);
        CollectionAssert.AreEqual((string[])["first"], _recorded);
    }

    [TestMethod]
    public void UnchangedCommandsRespectOrderAndCancellation()
    {
        using var batch = Batch(Capture());
        batch.RunPreCommands(_progress);
        Assert.Throws<OperationCanceledException>(() => batch.RunPostCommands(new(new CancellationToken(true))));
        batch.RunPostCommands(_progress);
        CollectionAssert.AreEqual((string[])["before", "after"], _recorded);
    }
}
