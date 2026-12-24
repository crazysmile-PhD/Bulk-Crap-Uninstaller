#nullable enable
using System;
using System.IO;
using System.Text.Json;
using BulkCrapUninstaller.Functions.Ratings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions;

[TestClass]
internal sealed class UninstallerRatingManagerTests
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bcu-rating-");
    private string Filename => Path.Combine(_directory.FullName, "Ratings.json");

    [TestCleanup]
    public void Clean() => _directory.Delete(true);

    [TestMethod]
    public void ReadingNeverCreatesFilesOrConsumesRemoteScores()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "RatingCashe_Avg.json"), """{"App":10}""");
        var ratings = new UninstallerRatingManager(_directory.FullName);
        Assert.AreEqual(UninstallerRating.Unknown, ratings.GetRating("App"));
        Assert.AreEqual(UninstallerRating.Unknown, ratings.GetRating(null));
        Assert.IsFalse(File.Exists(Filename));
    }

    [TestMethod]
    public void EditsPersistOnlyPersonalRatingsInOneFile()
    {
        var ratings = new UninstallerRatingManager(_directory.FullName);
        ratings.SetRatings(["A", "B"], UninstallerRating.Good);
        ratings.SetRatings(["B"], UninstallerRating.Bad);
        ratings.SetRatings(["C"], UninstallerRating.Neutral);
        Assert.HasCount(1, _directory.GetFiles());
        var loaded = new UninstallerRatingManager(_directory.FullName);
        Assert.AreEqual(UninstallerRating.Good, loaded.GetRating("A"));
        Assert.AreEqual(UninstallerRating.Bad, loaded.GetRating("B"));
        Assert.AreEqual(UninstallerRating.Neutral, loaded.GetRating("C"));
        Assert.AreEqual(UninstallerRating.Unknown, loaded.GetRating("D"));
    }

    [TestMethod]
    public void InvalidBatchCannotChangePreviousRatings()
    {
        var ratings = new UninstallerRatingManager(_directory.FullName);
        ratings.SetRatings(["A"], UninstallerRating.Good);
        Assert.Throws<ArgumentNullException>(() => ratings.SetRatings(["A", null!], UninstallerRating.Bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => ratings.SetRatings(["A"], UninstallerRating.Unknown));
        Assert.AreEqual(UninstallerRating.Good, ratings.GetRating("A"));
        Assert.AreEqual(UninstallerRating.Good, new UninstallerRatingManager(_directory.FullName).GetRating("A"));
    }

    [TestMethod]
    public void BrokenRatingsAreLeftForRecovery()
    {
        File.WriteAllText(Filename, "{");
        Assert.Throws<JsonException>(() => new UninstallerRatingManager(_directory.FullName));
        Assert.AreEqual("{", File.ReadAllText(Filename));
        File.WriteAllText(Filename, """{"A":99}""");
        Assert.Throws<InvalidDataException>(() => new UninstallerRatingManager(_directory.FullName));
    }

    [TestMethod]
    public void UnwritableDestinationLeavesNoTemporaryFileOrUnsavedRating()
    {
        var ratings = new UninstallerRatingManager(_directory.FullName);
        ratings.SetRatings(["A"], UninstallerRating.Good);
        using (var locked = File.Open(Filename, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                ratings.SetRatings(["A"], UninstallerRating.Bad);
                Assert.Fail("Replacing a file opened without delete sharing must fail.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A locked replacement can yield sharing violation or access denied.
                Assert.IsTrue(locked.CanRead);
            }
        }
        Assert.AreEqual(UninstallerRating.Good, ratings.GetRating("A"));
        Assert.AreEqual(UninstallerRating.Good, new UninstallerRatingManager(_directory.FullName).GetRating("A"));
        Assert.HasCount(1, _directory.GetFiles());
    }
}
