using System;
using System.IO;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StoreAppHelper;
using Windows.Foundation;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class StoreUninstallResultTests
    {
        private static readonly string[] Uninstall = { "/uninstall", "package" };

        [TestMethod]
        public void SuccessRequiresCompletedStatusAndSuccessfulResultRetrieval()
        {
            var read = false;
            PackageUninstallResult.Complete(AsyncStatus.Completed, () => read = true, () => null, () => null);
            Assert.IsTrue(read);
            Assert.Throws<InvalidOperationException>(() => PackageUninstallResult.Complete(
                AsyncStatus.Completed, () => throw new InvalidOperationException(), () => null, () => null));
            Assert.Throws<OperationCanceledException>(() => PackageUninstallResult.Complete(
                AsyncStatus.Canceled, () => { }, () => null, () => null));
            Assert.Throws<IOException>(() => PackageUninstallResult.Complete(
                AsyncStatus.Started, () => { }, () => null, () => null));
        }

        [TestMethod]
        public void DeploymentFailurePreservesCodeWhenErrorTextCannotBeRead()
        {
            const int failure = unchecked((int)0x80073CF1);
            var error = Assert.Throws<IOException>(() => PackageUninstallResult.Complete(
                AsyncStatus.Error, () => { }, () => new IOException("failure", failure),
                () => throw new InvalidOperationException("Error detail is unavailable")));
            Assert.AreEqual(failure, error.HResult);

            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var exitCode = StoreAppHelper.Program.Run(Uninstall, () => Array.Empty<App>(), _ => throw error,
                output, _ => Assert.Fail());
            Assert.AreEqual(failure, exitCode);
        }

        [TestMethod]
        public void MissingFailureCodeAndInvalidStatusNeverReportSuccess()
        {
            var missing = Assert.Throws<IOException>(() => PackageUninstallResult.Complete(
                AsyncStatus.Error, () => { }, () => null, () => null));
            Assert.AreNotEqual(0, missing.HResult);
            Assert.Throws<ArgumentException>(() => AppManager.UninstallApp(" "));
        }
    }
}
