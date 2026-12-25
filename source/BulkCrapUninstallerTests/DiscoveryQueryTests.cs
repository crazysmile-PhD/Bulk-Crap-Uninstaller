using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DiscoveryQueryTests
{
    [TestMethod]
    public void ReadsBothPipesAndRejectsPartialResultsFromFailedCommands()
    {
        var success = DiscoveryQueryProbe.Start("pipes");
        var output = DiscoveryQuery.Read(success, Encoding.Unicode, CancellationToken.None);
        Assert.IsNotNull(output);
        Assert.AreEqual(131072, output.Length);
        Assert.AreEqual(new string('A', 131072), output);
        var failure = Assert.Throws<IOException>(() =>
            DiscoveryQuery.Read(DiscoveryQueryProbe.Start("fail"), Encoding.Default, CancellationToken.None));
        StringAssert.Contains(failure.Message, "0x00000007", StringComparison.Ordinal);
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("SteamHelper.exe", 7, "", optionalProbe: true));
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("StoreAppHelper.exe", 59, "partial"));
    }

    [TestMethod]
    public void DeadlineAppliesEvenIfTheQueryClosesItsOutputEarly()
    {
        var command = DiscoveryQueryProbe.Start("close-pipes");
        var elapsed = Stopwatch.StartNew();
        Assert.Throws<TimeoutException>(() =>
            DiscoveryQuery.Read(command, Encoding.Default, CancellationToken.None, timeoutSeconds: 1));
        Assert.IsTrue(elapsed.Elapsed < TimeSpan.FromSeconds(10));
    }

    [TestMethod]
    public void CancellingDuringAQuietQueryStopsTheOwnedProcessWithoutPublishingAWarnedResult()
    {
        using var stop = new CancellationTokenSource();
        var directory = Directory.CreateTempSubdirectory("bcu-query-");
        var marker = Path.Combine(directory.FullName, "started");
        try
        {
            var command = DiscoveryQueryProbe.Start("quiet");
            command.Environment["BCU_QUERY_MARKER"] = marker;
            var warnings = new List<Exception>();
            using var scan = new ConcurrentApplicationFactory((progress, token) =>
                ApplicationUninstallerFactory.GetMiscUninstallerEntries(progress, [new FakeSource(command)],
                    warnings.Add, cancellationToken: token), stop.Token);
            var pid = 0;
            Assert.IsTrue(SpinWait.SpinUntil(() =>
            {
                try { return File.Exists(marker) && int.TryParse(File.ReadAllText(marker), out pid); }
                catch (IOException) { return false; }
            }, TimeSpan.FromSeconds(10)), "The synthetic process did not start.");
            using var process = Process.GetProcessById(pid);
            var result = Task.Run(() => scan.GetResults(_ => { }, new ListGenerationProgress(0, 1, "test")));
            stop.Cancel();
            Assert.Throws<OperationCanceledException>(() => result.WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult());
            Assert.IsTrue(process.WaitForExit(2000));
            Assert.IsEmpty(warnings);
        }
        finally { directory.Delete(true); }
    }

    private sealed class FakeSource(ProcessStartInfo command) : IIndependantUninstallerFactory
    {
        public string DisplayName => "Synthetic";
        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
            => throw new AssertFailedException("Missing cancellation token.");
        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            DiscoveryQuery.Read(command, Encoding.Default, cancellationToken);
            return [];
        }
    }
}
