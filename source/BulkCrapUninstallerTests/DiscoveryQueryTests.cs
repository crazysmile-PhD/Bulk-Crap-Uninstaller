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
    // Run an isolated, finite script as a stand-in for a helper. No BCU or package manager is launched.
    private static ProcessStartInfo Fake(string script) => new(Path.Combine(Environment.SystemDirectory,
        @"WindowsPowerShell\v1.0\powershell.exe"))
    {
        ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script }
    };

    [TestMethod]
    public void ReadsBothPipesAndRejectsPartialResultsFromFailedCommands()
    {
        var success = Fake("[Console]::OutputEncoding = [Text.Encoding]::Unicode; " +
            "[Console]::Error.Write('x' * 131072); [Console]::Write('A' * 131072)");
        Assert.AreEqual(new string('A', 131072), DiscoveryQuery.Read(success, Encoding.Unicode, CancellationToken.None));
        var failure = Assert.Throws<IOException>(() =>
            DiscoveryQuery.Read(Fake("[Console]::Write('partial'); exit 7"), Encoding.Default, CancellationToken.None));
        StringAssert.Contains(failure.Message, "0x00000007", StringComparison.Ordinal);
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("SteamHelper.exe", 7, "", optionalProbe: true));
        Assert.Throws<IOException>(() => DiscoveryHelper.CheckOutput("WinUpdateHelper.exe", 0, " Error: failure"));
    }

    [TestMethod]
    public void DeadlineAppliesEvenIfTheQueryClosesItsOutputEarly()
    {
        var command = Fake("[Console]::Out.Close(); [Threading.Thread]::Sleep(30000)");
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
            var command = Fake("[IO.File]::WriteAllText($env:BCU_QUERY_MARKER, [string]$PID); [Threading.Thread]::Sleep(30000)");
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
