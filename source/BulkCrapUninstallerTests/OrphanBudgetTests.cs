#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-54")]
public sealed class OrphanBudgetTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-orphan-limit-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static DirectoryInfo Product(DirectoryInfo parent, int depth)
    {
        var product = parent.CreateSubdirectory("ExampleFixture");
        File.WriteAllText(Path.Combine(product.FullName, "app.ini"), "fixture");
        var last = product;
        for (var i = 0; i < depth; i++) last = last.CreateSubdirectory("d");
        return product;
    }

    [TestMethod]
    [DataRow(32, false)]
    [DataRow(33, false)]
    [DataRow(36, false)]
    [DataRow(32, true)]
    [DataRow(33, true)]
    public void AProductAtTheBoundaryIsAllowedButDeeperBranchesAreReported(int depth, bool publisher)
    {
        var parent = publisher ? _root.CreateSubdirectory("SamplePublisher") : _root;
        var product = Product(parent, depth);
        var warnings = new List<Exception>();
        var scanner = new ProgramFilesOrphans([], warnings.Add);
        var visits = 0;
        var matches = scanner.FindAllJunk([_root], _ => visits++).OfType<FileSystemJunk>().ToArray();
        Assert.AreEqual((publisher ? 3 : 2) + Math.Min(depth, ScanBudget.MaxDepth), visits);
        if (depth == ScanBudget.MaxDepth)
        {
            Assert.IsEmpty(warnings);
            Assert.AreEqual(product.FullName, matches.Single().Path.FullName);
        }
        else
        {
            Assert.IsEmpty(matches);
            Assert.IsInstanceOfType<IOException>(warnings.Single());
        }
    }

    [TestMethod]
    [DataRow("folders")]
    [DataRow("items")]
    [DataRow("bytes")]
    public void AnExhaustedScanStopsOnceAndPropagatesToTheReview(string limit)
    {
        Product(_root, 6);
        var budget = limit switch
        {
            "folders" => new ScanBudget(100, maxDirectories: 2),
            "items" => new ScanBudget(2),
            _ => new ScanBudget(100, 1)
        };
        var inventory = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var visits = 0;
        var review = new CleanupReview(inventory, report =>
            new ProgramFilesOrphans([], report).FindAllJunk([_root, _root], _ => visits++, budget));
        Assert.IsTrue(budget.Exhausted);
        Assert.IsLessThanOrEqualTo(3, visits);
        Assert.IsEmpty(review.Candidates);
        Assert.HasCount(1, review.Warnings);
        Assert.IsInstanceOfType<IOException>(review.Warnings[0]);
    }

    [TestMethod]
    public void ADepthFailureStillAllowsAnIndependentProductToBeInspected()
    {
        Product(_root, 36);
        var good = _root.CreateSubdirectory("IndependentProduct");
        File.WriteAllText(Path.Combine(good.FullName, "app.ini"), "fixture");
        var warnings = new List<Exception>();
        var scanner = new ProgramFilesOrphans([], warnings.Add);
        var matches = scanner.FindAllJunk([_root]).OfType<FileSystemJunk>().ToArray();
        Assert.HasCount(1, warnings);
        Assert.AreEqual(good.FullName, matches.Single().Path.FullName);
    }
}
