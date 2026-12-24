#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class DiagnosticReportTests
{
    private static readonly Version Version = new(6, 3);
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-private-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    public void FilteredPreviewExactlyMatchesTheSingleArchiveEntry()
    {
        const string secret = @"C:\Users\Alice\access_token=secret";
        var error = new IOException(secret, new UnauthorizedAccessException(secret)) { Source = secret, HelpLink = secret };
        error.Data.Add(secret, secret);
        File.WriteAllLines(Path.Combine(_root.FullName, "BCUninstaller.log"),
        [
            "01:23:45 - Application startup", "01:24:01 - [Performance] Factory RegistryFactory took 740ms to finish",
            "[Performance] Factory " + secret + " took 700ms to finish",
            "[Performance] Factory RegistryFactory took " + secret + "ms to finish", secret
        ]);
        File.WriteAllText(Path.Combine(_root.FullName, "unrelated.log"), "[Performance] Factory DirectoryFactory took 40ms to finish");
        var report = new DiagnosticReport(error, Version, _root.FullName);
        StringAssert.Contains(report.Preview, nameof(IOException), StringComparison.Ordinal);
        StringAssert.Contains(report.Preview, nameof(UnauthorizedAccessException), StringComparison.Ordinal);
        StringAssert.Contains(report.Preview, "Application startup", StringComparison.Ordinal);
        StringAssert.Contains(report.Preview, "RegistryFactory 740 ms", StringComparison.Ordinal);
        Assert.DoesNotContain("secret", report.Preview);
        Assert.DoesNotContain("Alice", report.Preview);
        Assert.DoesNotContain("DirectoryFactory", report.Preview);
        Assert.IsFalse(Directory.Exists(Path.Combine(_root.FullName, "BCUninstaller")));

        using var buffer = new MemoryStream();
        report.WriteZip(buffer);
        buffer.Position = 0;
        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);
        var entry = zip.Entries.Single();
        Assert.AreEqual("BCU-report.txt", entry.Name);
        using var reader = new StreamReader(entry.Open());
        Assert.AreEqual(report.Preview, reader.ReadToEnd());
    }

    [TestMethod]
    public void LargeLogsReadOnlyTheBoundedTailOfFiveNewestKnownFiles()
    {
        using (var file = new StreamWriter(Path.Combine(_root.FullName, "BCUninstaller.log")))
        {
            file.WriteLine("[Performance] Factory SteamFactory took 987ms to finish");
            for (var i = 0; i < 100000; i++)
                file.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[Performance] Factory DirectoryFactory took {i}ms to finish"));
        }
        var oldest = Path.Combine(_root.FullName, "SteamHelper.log");
        File.WriteAllText(oldest, "Application startup");
        File.SetLastWriteTimeUtc(oldest, DateTime.UtcNow.AddDays(-1));
        foreach (var name in new[] { "OculusHelper", "ScriptHelper", "UniversalUninstaller", "StoreAppHelper" })
            File.WriteAllText(Path.Combine(_root.FullName, name + ".log"), "Application startup");
        var report = new DiagnosticReport(null, Version, _root.FullName);
        Assert.DoesNotContain("SteamFactory", report.Preview);
        Assert.DoesNotContain("SteamHelper", report.Preview);
        StringAssert.Contains(report.Preview, "DirectoryFactory 99999 ms", StringComparison.Ordinal);
        Assert.IsLessThan(512 * 1024, report.Preview.Length);
        var path = report.Save(_root.FullName);
        Assert.IsLessThanOrEqualTo(5L * 1024 * 1024, new FileInfo(path).Length);
    }

    [TestMethod]
    public void RotationPreservesOtherFilesAndNeverPublishesPartiallyWrittenArchives()
    {
        var path = new DiagnosticReport(null, Version, _root.FullName).Save(_root.FullName);
        var directory = Path.GetDirectoryName(path)!;
        var foreign = Path.Combine(directory, "BCU-report-personal.zip");
        File.WriteAllText(foreign, "keep me");
        var malformed = Path.Combine(directory, "BCU-report-99999999-999999-9999999-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.zip");
        File.WriteAllText(malformed, "keep this too");
        for (var i = 0; i < 7; i++)
            path = new DiagnosticReport(null, Version, _root.FullName).Save(_root.FullName);
        Assert.IsTrue(File.Exists(path));
        Assert.AreEqual(7, Directory.GetFiles(directory, "*.zip").Length);
        Assert.AreEqual("keep me", File.ReadAllText(foreign));
        Assert.AreEqual("keep this too", File.ReadAllText(malformed));
        Assert.IsEmpty(Directory.GetFiles(directory, "*.partial"));
    }

    [TestMethod]
    public void UnavailableProfileDoesNotAffectPreviewOrManualSave()
    {
        var report = new DiagnosticReport(null, Version, string.Empty);
        Assert.Throws<IOException>(() => report.Save(string.Empty));
        StringAssert.Contains(report.Preview, "BCU 6.3", StringComparison.Ordinal);
        using var buffer = new MemoryStream();
        report.WriteZip(buffer);
        Assert.IsGreaterThan(0L, buffer.Length);
    }

    [STATestMethod]
    public void OpeningAndClosingPreviewWritesNothing()
    {
        var report = new DiagnosticReport(null, Version, _root.FullName);
        using var preview = new ReportPreview(report, true);
        var content = preview.Controls.Find("reportContent", true).OfType<TextBox>().Single();
        Assert.IsTrue(content.ReadOnly);
        Assert.AreEqual(report.Preview, content.Text);
        Assert.IsNotNull(preview.CancelButton);
        Assert.IsNull(preview.AcceptButton);
        Assert.IsEmpty(_root.GetFileSystemInfos());
    }

    [TestMethod]
    public void OnlyTheFileManagerReceivesTheLocalFileName()
    {
        const string file = @"C:\Users\Alice Smith\Documents\local report.zip";
        var requests = new List<ProcessStartInfo>();
        ReportPreview.OpenIssue(file, requests.Add);
        Assert.HasCount(2, requests);
        Assert.AreEqual("https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues/new", requests[0].FileName);
        Assert.IsTrue(requests[0].UseShellExecute);
        Assert.IsEmpty(requests[0].Arguments);
        Assert.AreEqual("explorer.exe", Path.GetFileName(requests[1].FileName));
        Assert.IsTrue(Path.IsPathFullyQualified(requests[1].FileName));
        Assert.IsFalse(requests[1].UseShellExecute);
        Assert.AreEqual($"/select,\"{file}\"", requests[1].Arguments);
    }

    [TestMethod]
    public void BrowserFailureStillSelectsTheLocalReport()
    {
        var selected = false;
        Assert.Throws<InvalidOperationException>(() => ReportPreview.OpenIssue(@"C:\Reports\file.zip", info =>
        {
            if (info.UseShellExecute) throw new InvalidOperationException();
            selected = true;
        }));
        Assert.IsTrue(selected);
    }
}
