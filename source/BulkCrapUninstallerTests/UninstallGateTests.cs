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
    public void SelfRemovalOnlyUsesTheRegisteredInnoPairInThisExactDirectory()
    {
        var root = Directory.CreateTempSubdirectory("bcu self ");
        try
        {
            var directory = root.CreateSubdirectory("BCU").FullName;
            var file = Path.Combine(directory, "unins001.exe");
            var quoted = $"\"{file}\"";
            File.WriteAllText(file, "");
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(directory, directory, quoted));
            File.WriteAllText(Path.ChangeExtension(file, ".dat"), "");
            var command = App.SelfUninstallCommand(directory, directory, quoted);
            Assert.AreEqual(file, command.FileName);
            Assert.IsFalse(command.UseShellExecute);
            Assert.IsEmpty(command.Arguments);
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(directory, null, quoted));
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(directory, directory, quoted + " /silent"));
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(root.FullName, directory, quoted));
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(directory, root.FullName, quoted));
            var child = root.CreateSubdirectory(@"BCU\portable").FullName;
            Assert.Throws<NoWayToUninstallException>(() => App.SelfUninstallCommand(child, child, quoted));
        }
        finally { root.Delete(recursive: true); }
    }
}
