using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class FastSizeGeneratorTests
    {
        [TestMethod]
        public void ForegroundInventoryUsesReportedSizesUnlessMeasurementIsRequested()
        {
            Assert.IsFalse(new ApplicationDiscoveryOptions().MeasureMissingSizes);
            Assert.IsEmpty(InfoAdderManager.CreateDefaultInfoAdders(false).OfType<FastSizeGenerator>());
            var measure = InfoAdderManager.CreateDefaultInfoAdders(false, default, true).OfType<FastSizeGenerator>().Single();
            var entry = new ApplicationUninstallerEntry { InstallLocation = @"C:\Apps\Sample" };
            Assert.IsTrue(measure.CanRun(entry));
            entry.InferInstallLocation(entry.InstallLocation);
            Assert.IsFalse(measure.CanRun(entry));
        }

        [TestMethod]
        public void SizeProviderStartsOnlyWhenAnEligibleMissingSizeIsNeeded()
        {
            var initialized = 0;
            var measured = 0;
            var provider = new Lazy<Func<string, FileSize?>>(() =>
            {
                initialized++;
                return path => { measured++; return FileSize.FromKilobytes(123); };
            });
            var adder = new FastSizeGenerator(path => path == @"C:\Eligible", provider);
            var manager = new InfoAdderManager(new[] { adder });

            manager.AddMissingInformation(new ApplicationUninstallerEntry
                { InstallLocation = @"C:\Eligible", EstimatedSize = FileSize.FromKilobytes(10) });
            manager.AddMissingInformation(new ApplicationUninstallerEntry
                { InstallLocation = @"C:\Eligible" }, skipRunLast: true);
            manager.AddMissingInformation(new ApplicationUninstallerEntry { InstallLocation = @"C:\Ineligible" });
            Assert.AreEqual(0, initialized);
            Assert.AreEqual(0, measured);

            var target = new ApplicationUninstallerEntry { InstallLocation = @"C:\Eligible" };
            manager.AddMissingInformation(target);
            Assert.AreEqual(123L, target.EstimatedSize.GetKbSize());
            Assert.AreEqual(1, initialized);
            Assert.AreEqual(1, measured);

            manager.AddMissingInformation(new ApplicationUninstallerEntry { InstallLocation = @"C:\Eligible" });
            Assert.AreEqual(1, initialized);
            Assert.AreEqual(2, measured);
        }

        [TestMethod]
        public void UnavailableProviderLeavesExistingSizeUnchanged()
        {
            var provider = new Lazy<Func<string, FileSize?>>(() => _ => null);
            var adder = new FastSizeGenerator(_ => true, provider);
            var target = new ApplicationUninstallerEntry
                { InstallLocation = @"C:\Eligible", EstimatedSize = FileSize.FromKilobytes(15) };

            adder.AddMissingInformation(target);

            Assert.AreEqual(15L, target.EstimatedSize.GetKbSize());
        }

        [TestMethod]
        public void ConcurrentRequestsInitializeTheProviderOnce()
        {
            var initialized = 0;
            var provider = new Lazy<Func<string, FileSize?>>(() =>
            {
                Interlocked.Increment(ref initialized);
                return _ => FileSize.FromKilobytes(5);
            });
            var adder = new FastSizeGenerator(_ => true, provider);

            Parallel.For(0, 20, _ =>
            {
                var target = new ApplicationUninstallerEntry { InstallLocation = @"C:\Eligible" };
                adder.AddMissingInformation(target);
                Assert.AreEqual(5L, target.EstimatedSize.GetKbSize());
            });

            Assert.AreEqual(1, initialized);
        }
    }
}
