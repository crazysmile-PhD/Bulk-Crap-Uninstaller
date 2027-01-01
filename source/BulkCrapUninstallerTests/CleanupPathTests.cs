#nullable enable
using System.IO;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("StabilityRegression")]
[TestCategory("BCU-80")]
public sealed class CleanupPathTests
{
    private readonly DirectoryInfo _root = CleanupFixture.Create("bcu-audit-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    public void GeneratedRootCannotLookLikeAProtectedBackup()
    {
        Assert.IsFalse(Path.HasExtension(_root.Name), _root.Name);
        Assert.IsFalse(RecoveryData.IsProtectedPath(_root.FullName), _root.Name);
        AssertRemainingFile(_root, false);
    }

    [TestMethod]
    [DataRow("abcdefgh.bak", true)]
    [DataRow("abcdefgh.pdf", true)]
    [DataRow("abcdefgh.doc", true)]
    [DataRow("abcdefgh.asd", true)]
    [DataRow("abcdefgh.sav", true)]
    [DataRow("abcdefgh.SLN", true)]
    [DataRow("abcdefgh.pst", true)]
    [DataRow("abcdebac.kup", true)]
    [DataRow("draftabc.xyz", true)]
    [DataRow("recovery.xyz", true)]
    [DataRow("abcdefgh.xyz", false)]
    [DataRow("abcdef012345", false)]
    public void ADisappearingFolderDoesNotDisableProtectionForTheRemainingFile(string suffix, bool protect)
    {
        var parent = _root.CreateSubdirectory("bcu-audit-" + suffix);
        AssertRemainingFile(parent, protect);
    }

    private static void AssertRemainingFile(DirectoryInfo parent, bool protect)
    {
        var app = new ApplicationUninstallerEntry();
        var snapshot = new InventorySnapshot([app], true);
        var dir = parent.CreateSubdirectory("pending");
        var path = Path.Combine(parent.FullName, "kept.txt");
        File.WriteAllText(path, "fixture");
        var missing = new FileSystemJunk(dir, app, null);
        var remaining = new FileSystemJunk(new FileInfo(path), app, null);
        Assert.IsTrue(missing.CanReview && remaining.CanReview);
        dir.Delete();
        Assert.Throws<IOException>(missing.ValidateForRemoval);

        Assert.AreEqual(protect, RecoveryData.IsProtectedPath(path), parent.Name);
        var review = new CleanupReview(snapshot, _ => [missing, remaining], afterUninstall: true);
        Assert.IsEmpty(review.Warnings, parent.Name);
        Assert.IsTrue(review.CanDelete(snapshot), parent.Name);
        if (protect)
        {
            Assert.IsEmpty(review.Candidates, parent.Name);
            Assert.IsFalse(review.TryBeginRemoval(snapshot, [remaining], () => Assert.Fail()));
        }
        else
        {
            Assert.HasCount(1, review.Candidates, parent.Name);
            Assert.AreSame(remaining, review.Candidates[0]);
        }
        Assert.IsTrue(File.Exists(path));
    }
}
