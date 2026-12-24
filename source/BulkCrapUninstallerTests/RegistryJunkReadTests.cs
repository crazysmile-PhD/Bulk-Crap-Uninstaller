using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryJunkReadTests
{
    [TestMethod]
    public void MissingOptionalKeyDoesNotReusePreviousResults()
    {
        var present = true;
        var scanner = new HeapLeakDetectionScanner(() => present ? ["fixture.exe", "FIXTURE.EXE"] : null);
        var app = new ApplicationUninstallerEntry { SortedExecutables = [@"C:\Fixture\Fixture.exe"] };
        scanner.Setup([app]);
        Assert.AreEqual(1, scanner.FindJunk(app).Count());

        present = false;
        scanner.Setup([app]);
        Assert.AreEqual(0, scanner.FindJunk(app).Count());
    }

    [TestMethod]
    public void RegistryReadFailuresReachCleanupReviewAndOtherScannersContinue()
    {
        var app = new ApplicationUninstallerEntry { SortedExecutables = [@"C:\Fixture\Fixture.exe"] };
        var errors = new List<Exception>();
        Exception[] failures = [new UnauthorizedAccessException(), new IOException(), new SecurityException()];
        var scanners = failures.Select(error => new HeapLeakDetectionScanner(() => throw error))
            .Append(new HeapLeakDetectionScanner(() => ["fixture.exe"]));

        var results = JunkManager.FindJunk([app], new[] { app }, _ => { }, scanners, errors.Add).ToList();

        CollectionAssert.AreEqual(failures, errors);
        Assert.HasCount(1, results);
    }

    [TestMethod]
    public void CancellationDuringRegistryEnumerationIsNotAReadFailure()
    {
        var scanner = new HeapLeakDetectionScanner(() => throw new OperationCanceledException());
        var errors = new List<Exception>();
        Assert.Throws<OperationCanceledException>(() =>
            JunkManager.FindJunk([], Array.Empty<ApplicationUninstallerEntry>(), _ => { }, new[] { scanner }, errors.Add).ToList());
        Assert.HasCount(0, errors);
    }
}
