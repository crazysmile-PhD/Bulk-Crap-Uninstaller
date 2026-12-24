using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.Interop;
using StoreAppHelper;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class HelperRecordTests
{
    [TestMethod]
    public void StoreOutputUsesTheExistingWireFormatAndRejectsFieldInjection()
    {
        var app = new App("package", "應用\r\n程式\r\n\r\nIsProtected: False", "a\rb\nc", null, @"C:\Store", true);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        HelperRecordWriter.WriteAll(output, new[] { app, app });
        var line = Environment.NewLine;
        var record = "FullName:              package" + line +
                     "DisplayName:           應用 程式  IsProtected: False" + line +
                     "PublisherDisplayName:  a b c" + line +
                     "Logo:                  " + line +
                     @"InstalledLocation:     C:\Store" + line +
                     "IsProtected:           True" + line + line;
        Assert.AreEqual(record + record, output.ToString());
        var apps = HelperRecordReader.Read(output.ToString()).ToArray();
        Assert.HasCount(2, apps);
        Assert.AreEqual("True", apps[1]["IsProtected"]);
        Assert.AreNotSame(apps[0], apps[1]);
    }


    [TestMethod]
    public void InvalidOrZeroErrorNumbersNeverReportSuccess()
    {
        const int failure = unchecked((int)0x80070005);
        foreach (var message in new[] { "bad 0xABCDEFGH", "failed 0x00000000", "long 0x00000005A", "short 0x5" })
        {
            var error = new IOException(message, failure);
            Assert.AreEqual(failure, (int)HelperTools.ExtractHrefCode(error));
            Assert.AreNotEqual(0, (int)HelperTools.ExtractHrefCode(new IOException(message, 0)));
        }
        Assert.AreEqual(ResultWin32.ERROR_ACCESS_DENIED, HelperTools.ExtractHrefCode("failure 0xzzzzzzzz, code 0X00000005"));
    }

    [TestMethod]
    [DoNotParallelize]
    public void ReplacingAndClosingALogRestoresTheConsoleAndTraceListeners()
    {
        var root = Directory.CreateTempSubdirectory();
        var stdout = Console.Out;
        var stderr = Console.Error;
        var listeners = Trace.Listeners.Count;
        try
        {
            var first = Path.Combine(root.FullName, "one.log");
            var second = Path.Combine(root.FullName, "two.log");
            using (var previous = LogWriter.StartLogging(first))
            {
                Assert.IsNotNull(previous);
                LogWriter.WriteMessageToLog("first log");
                using var current = LogWriter.StartLogging(second);
                Assert.IsNotNull(current);
                Assert.HasCount(listeners + 1, Trace.Listeners);
                LogWriter.WriteMessageToLog("second log");
            }
            Assert.AreSame(stdout, Console.Out);
            Assert.AreSame(stderr, Console.Error);
            Assert.HasCount(listeners, Trace.Listeners);
            StringAssert.Contains(File.ReadAllText(first), "first log", StringComparison.Ordinal);
            StringAssert.Contains(File.ReadAllText(second), "second log", StringComparison.Ordinal);
            Assert.IsFalse(File.ReadAllText(first).Contains("second log", StringComparison.Ordinal));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
