#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Functions.ApplicationList;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class CertificateScannerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void DuplicateRowsAreInspectedOnceAndFinalBatchIsDelivered()
    {
        var rows = Enumerable.Range(0, 87).Select(_ => new ApplicationUninstallerEntry()).ToArray();
        var delivered = new List<ApplicationUninstallerEntry>();
        var progress = new List<int>();
        var calls = 0;
        using var done = new ManualResetEventSlim();
        using var scan = new CertificateScanner(new object(), static post => post(), (items, left) =>
        {
            delivered.AddRange(items);
            progress.Add(left);
            if (left == 0) done.Set();
        }, _ => calls++);
        scan.Scan(rows.Concat(rows));
        Assert.IsTrue(done.Wait(Timeout));
        Assert.AreEqual(rows.Length, calls);
        CollectionAssert.AreEqual(rows, delivered);
        Assert.AreEqual(0, progress[^1]);
        Assert.IsTrue(progress.Count >= 3);
        Assert.IsTrue(progress.SequenceEqual(progress.OrderDescending()));
    }

    [TestMethod]
    public void ReplacingAViewWhileItsFirstFileIsBeingReadDoesNotStrandNewWork()
    {
        var first = new ApplicationUninstallerEntry();
        var cancelled = new ApplicationUninstallerEntry();
        var last = new ApplicationUninstallerEntry();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var visited = new List<ApplicationUninstallerEntry>();
        var visible = new List<ApplicationUninstallerEntry>();
        using var scan = new CertificateScanner(new object(), static post => post(), (items, left) =>
        {
            visible.AddRange(items);
            if (left == 0) done.Set();
        }, item =>
        {
            visited.Add(item);
            if (!ReferenceEquals(item, first)) return;
            started.Set();
            release.Wait(Timeout);
        });
        scan.Scan([first, cancelled]);
        try
        {
            Assert.IsTrue(started.Wait(Timeout));
            scan.Scan([last]);
        }
        finally { release.Set(); }
        Assert.IsTrue(done.Wait(Timeout));
        CollectionAssert.AreEqual(new[] { first, last }, visited);
        CollectionAssert.AreEqual(new[] { last }, visible);
    }

    [TestMethod]
    public void OldCallbacksCannotUpdateANewerViewOrAClosedWindow()
    {
        using var pending = new BlockingCollection<Action>();
        var delivered = 0;
        using var scanner = new CertificateScanner(new object(), pending.Add, (_, _) => delivered++);
        scanner.Scan([new ApplicationUninstallerEntry()]);
        Assert.IsTrue(pending.TryTake(out var notify, Timeout));
        scanner.Stop();
        notify();
        Assert.AreEqual(0, delivered);
        scanner.Scan([new ApplicationUninstallerEntry()]);
        Assert.IsTrue(pending.TryTake(out notify, Timeout));
        scanner.Dispose();
        notify();
        Assert.AreEqual(0, delivered);
    }

    [TestMethod]
    public void NewInventoryNeverInheritsACertificateFromTheSameApplicationId()
    {
        var oldEntry = new ApplicationUninstallerEntry { RegistryKeyName = "editor" };
        Assert.IsNull(oldEntry.GetCertificate());
        Assert.IsTrue(oldEntry.CertificateChecked);
        var newEntry = new ApplicationUninstallerEntry { RegistryKeyName = oldEntry.RegistryKeyName };
        Assert.IsFalse(newEntry.CertificateChecked);
        Assert.IsNull(newEntry.CertificateValid);
    }

    [TestMethod]
    public void ASystemHostDoesNotEstablishTrustInAnApplication()
    {
        var installer = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        foreach (var kind in new[] { UninstallerType.Msiexec, UninstallerType.StoreApp, UninstallerType.PowerShell, UninstallerType.Nsis })
        {
            var entry = new ApplicationUninstallerEntry
            {
                IsValid = true, UninstallerKind = kind, UninstallerFullFilename = installer, SortedExecutables = [installer]
            };
            Assert.IsNull(CertificateGetter.TryGetCertificate(entry));
        }
    }

    [TestMethod]
    public void LocalDocumentsCannotExpandAnExternalDtd()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "<!DOCTYPE string [<!ENTITY value 'not allowed'>]><string>&value;</string>");
            Assert.Throws<InvalidOperationException>(() => SerializationTools.DeserializeFromXml<string>(file));
        }
        finally { File.Delete(file); }
    }
}
