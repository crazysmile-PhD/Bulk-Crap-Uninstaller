#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
public sealed class PhysicalDriveMapTests
{
    [TestMethod]
    public void GroupPreservesDiskOrderInputOrderAndUnknownRoots()
    {
        var map = new PhysicalDriveMap(() => PhysicalDriveMap.BuildIndex(
            [("disk1", "part1"), ("disk2", "part2"), ("disk1", "part3")],
            [("part1", "Win32_LogicalDisk.DeviceID=\"C:\""), ("part2", "Win32_LogicalDisk.DeviceID=\"D:\""),
             ("PART3", "Win32_LogicalDisk.DeviceID=\"E:\""), ("part2", "Win32_LogicalDisk.DeviceID=\"E:\"")]));
        string[] input = [@"D:\one", @"\\server\share\two", @"e:\three", @"C:\four", @"e:\three", @"Z:\five"];
        var buckets = map.Group(input, path => Path.GetPathRoot(path)!);

        Assert.HasCount(3, buckets);
        CollectionAssert.AreEqual(new[] { input[2], input[3], input[4] }, buckets[0].ToArray());
        CollectionAssert.AreEqual(new[] { input[0] }, buckets[1].ToArray());
        CollectionAssert.AreEqual(new[] { input[1], input[5] }, buckets[2].ToArray());
    }

    [TestMethod]
    public void OnlyMixedRootsReadTopologyOncePerScan()
    {
        var reads = 0;
        Dictionary<string, int> ReadIndex()
        {
            reads++;
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [@"C:\"] = 0 };
        }

        var first = new PhysicalDriveMap(ReadIndex);
        Assert.IsEmpty(first.Group(Array.Empty<string>(), root => root));
        string[] single = [@"D:\"];
        Assert.AreSame(single, first.Group(single, _ => throw new AssertFailedException("Unexpected root lookup")).Single());
        string[] sameRoot = [@"C:\", @"c:\"];
        Assert.AreSame(sameRoot, first.Group(sameRoot, root => root).Single());
        Assert.AreEqual(0, reads);

        string[] mixed = [@"D:\", @"C:\"];
        first.Group(mixed, root => root);
        first.Group(mixed, root => root);
        Assert.AreEqual(1, reads);
        new PhysicalDriveMap(ReadIndex).Group(mixed, root => root);
        Assert.AreEqual(2, reads);
    }

    [TestMethod]
    public void UnavailableTopologyUsesTheOriginalInputAndAvoidsRepeatedQueries()
    {
        var reads = 0;
        var map = new PhysicalDriveMap(() =>
        {
            reads++;
            throw new UnauthorizedAccessException();
        });
        string[] input = [@"D:\", @"C:\", @"D:\"];

        Assert.AreSame(input, map.Group(input, root => root).Single());
        Assert.AreSame(input, map.Group(input, root => root).Single());
        Assert.AreEqual(1, reads);
    }
}
