#nullable enable
using System;
using System.IO;
using System.Threading;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Uninstaller;
using App = BulkCrapUninstaller.Program;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class UninstallGateTests
{
    [TestMethod]
    public void ModalReentryAndOtherThreadsCannotStartAnotherOperation()
    {
        var gate = new UninstallGate();
        bool? concurrent = null;
        bool? read = null;
        using (var active = gate.TryEnter())
        {
            Assert.IsNotNull(active);
            using var nested = gate.TryEnter();
            Assert.IsNull(nested);

            var thread = new Thread(() =>
            {
                using var other = gate.TryEnter();
                concurrent = other != null;
                read = Monitor.TryEnter(gate.FileAccess);
                if (read.Value) Monitor.Exit(gate.FileAccess);
            }) { IsBackground = true };
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(false, concurrent);
            Assert.AreEqual(false, read);
        }
        Assert.IsFalse(Monitor.IsEntered(gate.FileAccess));
    }

    [TestMethod]
    public void CancellationFailureAndRepeatedDisposeCannotStrandOrReleaseAnotherOperation()
    {
        var gate = new UninstallGate();
        void Cancel()
        {
            using var operation = gate.TryEnter();
            Assert.IsNotNull(operation);
            throw new OperationCanceledException();
        }
        void Fail()
        {
            using var operation = gate.TryEnter();
            Assert.IsNotNull(operation);
            throw new IOException();
        }
        Assert.Throws<OperationCanceledException>(Cancel);
        Assert.Throws<IOException>(Fail);
        using var first = gate.TryEnter();
        Assert.IsNotNull(first);
        first.Dispose();
        using var next = gate.TryEnter();
        Assert.IsNotNull(next);
        first.Dispose();
        using var rejected = gate.TryEnter();
        Assert.IsNull(rejected);
    }

    [TestMethod]
    [DataRow("cmd.exe /c whoami")]
    [DataRow(@"..\tools\remove.exe")]
    [DataRow(@"\\server\share\remove.exe")]
    [DataRow(@"C:\program.exe:other.exe")]
    [DataRow(@"C:\notes.txt")]
    [DataRow(@"C:\Windows\System32\msiexec.exe /x {00000000-0000-0000-0000-000000000000}")]
    public void ConfiguredToolsCannotUseSearchPathsAssociationsOrSpecialHosts(string command) =>
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.ConfiguredCommand(command));

    [TestMethod]
    public void SelfRemovalUsesTheExactCurrentProductAndSystemInstaller()
    {
        var product = Guid.NewGuid();
        var start = App.SelfUninstallCommand(product, product);
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), start.FileName);
        Assert.IsFalse(start.UseShellExecute);
        Assert.AreEqual("/X" + product.ToString("B"), start.ArgumentList[0]);
        Assert.HasCount(1, start.ArgumentList);
    }

    [TestMethod]
    public void MissingOrReplacedProductCannotBeRemovedFromTheRunningCopy()
    {
        var product = Guid.NewGuid();
        Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(Guid.Empty, Guid.Empty));
        Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(Guid.Empty, product));
        Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(product, Guid.Empty));
        Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(product, Guid.NewGuid()));
    }
}
