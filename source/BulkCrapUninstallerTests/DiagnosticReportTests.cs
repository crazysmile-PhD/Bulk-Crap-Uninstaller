#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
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
    public void DraftAndArchiveExcludeMessagesPathsCommandLinesAndUnrelatedFiles()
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
        var draft = Uri.UnescapeDataString(report.Draft.AbsoluteUri);
        StringAssert.Contains(draft, nameof(IOException), StringComparison.Ordinal);
        StringAssert.Contains(draft, "0x80131620", StringComparison.Ordinal);
        Assert.DoesNotContain("Steps to reproduce", draft);
        Assert.DoesNotContain("Alice", draft);
        Assert.DoesNotContain("secret", draft);
        Assert.DoesNotContain("RegistryFactory", draft);
        Assert.IsLessThan(1800, report.Draft.AbsoluteUri.Length);
        Assert.IsFalse(Directory.Exists(Path.Combine(_root.FullName, "BCUninstaller")));

        var text = ReadArchive(report.Save(_root.FullName));
        StringAssert.Contains(text, nameof(IOException), StringComparison.Ordinal);
        StringAssert.Contains(text, nameof(UnauthorizedAccessException), StringComparison.Ordinal);
        StringAssert.Contains(text, "Application startup", StringComparison.Ordinal);
        StringAssert.Contains(text, "RegistryFactory 740 ms", StringComparison.Ordinal);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("Alice", text);
        Assert.DoesNotContain("DirectoryFactory", text);
    }

    private static string ReadArchive(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.Entries.Single();
        Assert.AreEqual("BCU-report.txt", entry.Name);
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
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
        var path = report.Save(_root.FullName);
        var content = ReadArchive(path);
        Assert.DoesNotContain("SteamFactory", content);
        Assert.DoesNotContain("SteamHelper", content);
        StringAssert.Contains(content, "DirectoryFactory 99999 ms", StringComparison.Ordinal);
        Assert.IsLessThan(512 * 1024, content.Length);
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
    public void UnavailableProfileStillOpensTheDraft()
    {
        var report = new DiagnosticReport(null, Version, string.Empty);
        var requests = new List<ProcessStartInfo>();
        Assert.IsNotNull(report.Open(string.Empty, requests.Add));
        Assert.AreEqual(report.Draft.AbsoluteUri, requests.Single().FileName);
    }

    [TestMethod]
    public void OnlyTheFileManagerReceivesTheLocalFileName()
    {
        var report = new DiagnosticReport(null, Version, _root.FullName);
        var requests = new List<ProcessStartInfo>();
        var profile = _root.CreateSubdirectory("Alice Smith");
        Assert.IsNull(report.Open(profile.FullName, requests.Add));
        Assert.HasCount(2, requests);
        Assert.IsTrue(requests[0].UseShellExecute);
        var browser = requests.Single(x => x.UseShellExecute);
        var explorer = requests.Single(x => !x.UseShellExecute);
        var url = new Uri(browser.FileName);
        Assert.AreEqual("https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues/new", url.GetLeftPart(UriPartial.Path));
        Assert.DoesNotContain("Alice", url.AbsoluteUri);
        StringAssert.Contains(url.Query, "title=", StringComparison.Ordinal);
        StringAssert.Contains(url.Query, "body=", StringComparison.Ordinal);
        Assert.IsEmpty(browser.Arguments);
        Assert.AreEqual("explorer.exe", Path.GetFileName(explorer.FileName));
        Assert.IsTrue(Path.IsPathFullyQualified(explorer.FileName));
        var file = profile.GetFiles("*.zip", SearchOption.AllDirectories).Single();
        Assert.AreEqual($"/select,\"{file.FullName}\"", explorer.Arguments);
    }

    [TestMethod]
    public void BrowserFailureStillSelectsTheLocalReport()
    {
        var report = new DiagnosticReport(null, Version, _root.FullName);
        var selected = false;
        var failure = report.Open(_root.FullName, info =>
        {
            if (info.UseShellExecute) throw new InvalidOperationException();
            selected = true;
        });
        Assert.IsNotNull(failure);
        Assert.IsTrue(selected);
    }

    [TestMethod]
    public void ExplorerFailureStillOpensTheDraftAndShowsThePath()
    {
        var report = new DiagnosticReport(null, Version, _root.FullName);
        var opened = false;
        var failure = report.Open(_root.FullName, info =>
        {
            if (!info.UseShellExecute) throw new InvalidOperationException();
            opened = true;
        });
        Assert.IsTrue(opened);
        StringAssert.Contains(failure, _root.GetFiles("*.zip", SearchOption.AllDirectories).Single().FullName, StringComparison.Ordinal);
    }

    [TestMethod]
    public void IssueIsReadyToSubmitWithoutPromptsOrFreeFormBuildMetadata()
    {
        var history = new ActivityHistory();
        history.Record(ReportActivity.Scan);
        for (var i = 0; i < 10; i++) history.Record(ReportActivity.ReviewRegistrations);
        var error = Assert.Throws<IOException>(() => FolderRemoval.Review("relative-private-path"));
        var report = new DiagnosticReport(error, Version, _root.FullName, true,
            "6.3+1234567890abcdef0123456789abcdef01234567", history);
        var draft = Uri.UnescapeDataString(report.Draft.AbsoluteUri);
        StringAssert.Contains(draft, "Application crash", StringComparison.Ordinal);
        StringAssert.Contains(draft, "FolderRemoval.Review", StringComparison.Ordinal);
        StringAssert.Contains(draft, "Build 1234567890ab", StringComparison.Ordinal);
        StringAssert.Contains(draft, "Review uninstall registrations", StringComparison.Ordinal);
        Assert.DoesNotContain("Scan applications", draft);
        Assert.DoesNotContain("relative-private-path", draft);
        Assert.DoesNotContain("Expected result", draft);
        Assert.IsLessThan(1800, report.Draft.AbsoluteUri.Length);
        var manual = new DiagnosticReport(null, Version, string.Empty, build: "6.3+secret", activity: history);
        Assert.DoesNotContain("secret", manual.Draft.AbsoluteUri);
        Assert.DoesNotContain("1. ", Uri.UnescapeDataString(manual.Draft.AbsoluteUri));
    }
}
