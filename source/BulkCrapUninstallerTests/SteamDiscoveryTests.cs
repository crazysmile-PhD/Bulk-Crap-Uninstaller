using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class SteamDiscoveryTests
{
    [TestMethod]
    public void OnlyAConfirmedMissingClientIsOptional()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int Probe(Func<string?> find) => SteamHelper.Program.ProbeSteamLocation(find, output, error);
        Assert.AreEqual(59, Probe(() => null));
        Assert.HasCount(0, SteamFactory.ReadEntries(null, () => throw new AssertFailedException()));
        var failure = Probe(() => throw new UnauthorizedAccessException("denied"));
        Assert.AreEqual(30, failure);
        StringAssert.Contains(error.ToString(), "denied", StringComparison.Ordinal);
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("SteamHelper.exe", failure, "", optionalProbe: true));
        Assert.Throws<OperationCanceledException>(() => Probe(() => throw new OperationCanceledException()));
    }

    [TestMethod]
    public void InstalledClientSurvivesAnEmptyListButInvalidResponsesAreReported()
    {
        var root = Directory.CreateTempSubdirectory("bcu-steam-discovery-");
        try
        {
            using var output = new StringWriter();
            Assert.AreEqual(0, SteamHelper.Program.ProbeSteamLocation(() => root.FullName, output, TextWriter.Null));
            var client = SteamFactory.ReadEntries(output.ToString(), () => DiscoveryHelper.ParseRecords("")).Single();
            Assert.AreEqual("Steam", client.RatingId);
            Assert.AreEqual(root.FullName, client.InstallLocation);
            foreach (var probe in new[] { "", "Error: missing", Path.Combine(root.FullName, "missing") })
                Assert.Throws<InvalidDataException>(() => SteamFactory.ReadEntries(probe, () => throw new AssertFailedException()));

            const string fields = "\nName: Game\nUninstallString: fake\nSizeOnDisk: 1024\nInstallDirectory: ";
            foreach (var row in new[] { "ignored-row", "AppId: 0", "AppId: -1", "AppId: +1", "AppId: bad", "AppId: 1" + fields + "relative" })
                Assert.Throws<InvalidDataException>(() => SteamFactory.ReadEntries(root.FullName, () => DiscoveryHelper.ParseRecords(row)));
            Assert.HasCount(2, SteamFactory.ReadEntries(root.FullName, () => DiscoveryHelper.ParseRecords("AppId: 1" + fields)));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void MissingLibraryFilesAreOptionalButAnUnreadableLibraryIsReported()
    {
        var root = Directory.CreateTempSubdirectory("bcu-steam-libraries-");
        try
        {
            Assert.IsFalse(SteamInstallation.FindSteamAppsLocations(root.FullName).Any());
            root.CreateSubdirectory(@"config\libraryfolders.vdf");
            Assert.Throws<InvalidDataException>(() => SteamInstallation.FindSteamAppsLocations(root.FullName).ToArray());
        }
        finally { root.Delete(true); }
    }
}
