#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StoreAppHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class StoreAppCommandTests
    {
        private static readonly string[] Query = { "/QUERY" };
        private static readonly string[] Uninstall = { "/Uninstall", "Example_1.0.0.0_x64__publisher" };
        private static readonly string[] Invalid = { "/query", "extra" };
        private static readonly string[] MisleadingErrors = { "failure 0xG0000000", "failure 0x00000000" };
        private static readonly App[] Apps = { new("Example_1.0.0.0_x64__publisher", "Example", "Publisher", "", @"C:\Apps\Example", false) };

        [TestMethod]
        public void QueryProducesMetadataWithoutInvokingUninstall()
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var uninstallCalls = 0;
            var code = StoreAppHelper.Program.Run(Query, () => Apps, _ => uninstallCalls++, output, _ => Assert.Fail());
            Assert.AreEqual(0, code);
            Assert.AreEqual(0, uninstallCalls);
            StringAssert.Contains(output.ToString(), "Example_1.0.0.0_x64__publisher", StringComparison.Ordinal);
        }

        [TestMethod]
        public void UninstallReceivesOnlyTheRequestedPackage()
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            string? requested = null;
            var queryCalls = 0;
            var code = StoreAppHelper.Program.Run(Uninstall, () => { queryCalls++; return Array.Empty<App>(); }, name => requested = name, output, _ => Assert.Fail());
            Assert.AreEqual(0, code);
            Assert.AreEqual(0, queryCalls);
            Assert.AreEqual(Uninstall[1], requested);
        }

        [TestMethod]
        public void InvalidCommandsAndFailuresAreNotReportedAsSuccess()
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var operations = 0;
            IEnumerable<App> QueryFailure() { operations++; throw new InvalidOperationException("query failed"); }
            void NoUninstall(string _) { operations++; }
            Exception? logged = null;
            var invalid = StoreAppHelper.Program.Run(Invalid, QueryFailure, NoUninstall, output, ex => logged = ex);
            Assert.AreNotEqual(0, invalid);
            Assert.AreEqual(0, operations);
            var failed = StoreAppHelper.Program.Run(Query, QueryFailure, NoUninstall, output, ex => logged = ex);
            Assert.AreNotEqual(0, failed);
            Assert.IsInstanceOfType<InvalidOperationException>(logged);

            var ioFailure = new IOException("Deployment failed", unchecked((int)0x80070005));
            var uninstall = StoreAppHelper.Program.Run(Uninstall, () => Array.Empty<App>(), _ => throw ioFailure, output, _ => Assert.Fail());
            Assert.AreEqual(ioFailure.HResult, uninstall);
        }

        [TestMethod]
        public void IoFailuresNeverBecomeSuccessfulExitCodes()
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            foreach (var message in MisleadingErrors)
            {
                var failure = new IOException(message, unchecked((int)0x80070005));
                var code = StoreAppHelper.Program.Run(Uninstall, () => Array.Empty<App>(), _ => throw failure, output, _ => Assert.Fail());
                Assert.AreEqual(failure.HResult, code);
            }

            var zeroHResult = new IOException("failure 0x00000000", 0);
            var queryCode = StoreAppHelper.Program.Run(Query, () => throw zeroHResult, _ => Assert.Fail(), output, _ => { });
            Assert.AreNotEqual(0, queryCode);
        }

    }
}
