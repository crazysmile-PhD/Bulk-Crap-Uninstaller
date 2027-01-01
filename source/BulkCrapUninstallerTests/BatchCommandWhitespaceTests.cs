using System.Collections.Generic;
using System.Threading;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-94")]
public sealed class BatchCommandWhitespaceTests
{
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void OnlyNonblankLinesAreCountedAndRunVerbatim(bool post, bool windowsLineBreak)
    {
        var newline = windowsLineBreak ? "\r\n" : "\n";
        const string first = "  \"fixture path.exe\" \"a  b\"  ";
        const string second = "fixture.exe\t\" c \"";
        var script = string.Join(newline, "\t", first, "", "  ", "\t \t", "\u3000", second, " ");
        var settings = new Settings
        {
            ExternalEnable = true, AdvancedSimulate = false,
            ExternalPreCommands = script, ExternalPostCommands = script
        };
        var progress = new LoadingProgress(CancellationToken.None);
        var calls = new List<string>();
        using var batch = new BatchCommands(UninstallOptions.Capture(settings, false, false), settings, line =>
        {
            var update = progress.TakeLatest();
            Assert.IsNotNull(update);
            Assert.AreEqual(2, update.Value.Maximum);
            Assert.AreEqual(calls.Count, update.Value.Value);
            calls.Add(line);
            return 0;
        });
        if (post) batch.RunPostCommands(progress);
        else batch.RunPreCommands(progress);
        CollectionAssert.AreEqual(new[] { first, second }, calls);
    }

    [TestMethod]
    public void WhitespaceOnlyConfigurationDoesNotStartAnOperation()
    {
        var settings = new Settings
        {
            ExternalEnable = true, AdvancedSimulate = false,
            ExternalPreCommands = "  \t\r\n  ", ExternalPostCommands = "\n\t"
        };
        using var batch = new BatchCommands(UninstallOptions.Capture(settings, false, false), settings, _ => 1);
        Assert.IsFalse(batch.HasPreCommands);
        Assert.IsFalse(batch.HasPostCommands);
        var progress = new LoadingProgress(CancellationToken.None);
        batch.RunPreCommands(progress);
        batch.RunPostCommands(progress);
        Assert.IsNull(progress.TakeLatest());
    }
}
