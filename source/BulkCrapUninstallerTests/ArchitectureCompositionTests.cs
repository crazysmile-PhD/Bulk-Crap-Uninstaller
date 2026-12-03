using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class ArchitectureCompositionTests
    {
        [TestMethod]
        public void IndependentDiscoveryUsesOnlySuppliedSources()
        {
            var enabled = new FakeFactory("Enabled");
            var notSupplied = new FakeFactory("Not supplied");
            var nestedReports = new List<bool>();
            var results = ApplicationUninstallerFactory.GetMiscUninstallerEntries(
                report => nestedReports.Add(report.Inner != null), new[] { enabled });

            Assert.AreEqual(1, results.Count);
            Assert.AreEqual("Enabled", results[0].DisplayName);
            Assert.AreEqual(1, enabled.Calls);
            Assert.AreEqual(0, notSupplied.Calls);
            CollectionAssert.AreEqual(new[] { false, true }, nestedReports);
        }

        [TestMethod]
        public void IndependentDiscoveryPropagatesCancellationFromSourceProgress()
        {
            var source = new FakeFactory("Source");
            Assert.Throws<OperationCanceledException>(() => ApplicationUninstallerFactory.GetMiscUninstallerEntries(
                report => { if (report.Inner != null) throw new OperationCanceledException(); }, new[] { source }));
        }

        [TestMethod]
        public void BuiltInIndependentSourcesKeepTheirMergeOrder()
        {
            var actual = ApplicationUninstallerFactory.CreateDefaultIndependentFactories(new ApplicationDiscoveryOptions()).Select(x => x.GetType()).ToArray();
            var expected = new[]
            {
                typeof(ChocolateyFactory), typeof(OculusFactory), typeof(PredefinedFactory),
                typeof(ScoopFactory), typeof(ScriptFactory), typeof(SteamFactory),
                typeof(StoreAppFactory), typeof(WindowsFeatureFactory), typeof(WindowsUpdateFactory)
            };
            CollectionAssert.AreEqual(expected, actual);
        }

        [TestMethod]
        public void BuiltInIndependentSourcesFollowTheExplicitScanOptions()
        {
            var options = new ApplicationDiscoveryOptions
            {
                ScanChocolatey = false, ScanOculus = false, ScanPreDefined = false, ScanScoop = false,
                ScanStoreApps = false, ScanWinFeatures = false, ScanSteam = true, ScanWinUpdates = true
            };
            var sources = ApplicationUninstallerFactory.CreateDefaultIndependentFactories(options).Select(x => x.GetType()).ToArray();
            CollectionAssert.AreEqual(new[] { typeof(SteamFactory), typeof(WindowsUpdateFactory) }, sources);
        }

        [TestMethod]
        public void DirectorySettingsAreCapturedForEachScan()
        {
            var originalCustom = UninstallToolsGlobalConfig.AutoDetectCustomProgramFiles;
            var originalRemovable = UninstallToolsGlobalConfig.AutoDetectScanRemovable;
            try
            {
                UninstallToolsGlobalConfig.AutoDetectCustomProgramFiles = true;
                UninstallToolsGlobalConfig.AutoDetectScanRemovable = false;
                var first = UninstallToolsGlobalConfig.CaptureDiscoveryOptions();

                UninstallToolsGlobalConfig.AutoDetectCustomProgramFiles = false;
                UninstallToolsGlobalConfig.AutoDetectScanRemovable = true;
                var second = UninstallToolsGlobalConfig.CaptureDiscoveryOptions();

                Assert.IsTrue(first.AutoDetectCustomProgramFiles);
                Assert.IsFalse(first.AutoDetectScanRemovable);
                Assert.IsFalse(second.AutoDetectCustomProgramFiles);
                Assert.IsTrue(second.AutoDetectScanRemovable);
            }
            finally
            {
                UninstallToolsGlobalConfig.AutoDetectCustomProgramFiles = originalCustom;
                UninstallToolsGlobalConfig.AutoDetectScanRemovable = originalRemovable;
            }
        }

        [TestMethod]
        public void JunkScanUsesSuppliedScanners()
        {
            var target = new ApplicationUninstallerEntry { DisplayName = "Test application" };
            var scanner = new FakeJunkScanner();
            var results = JunkManager.FindJunk(new[] { target }, new[] { target }, _ => { }, new[] { scanner }).ToList();

            Assert.AreEqual(0, results.Count);
            Assert.AreEqual(1, scanner.SetupCalls);
            Assert.AreEqual(1, scanner.ScanCalls);
            Assert.AreSame(target, scanner.ScannedTarget);
        }

        [TestMethod]
        public void OrdinaryJunkScanDoesNotIncludeOrphanDirectoryScanner()
        {
            var scanners = JunkManager.CreateDefaultJunkScanners().ToArray();
            Assert.AreEqual(22, scanners.Length);
            Assert.IsFalse(scanners.Any(x => x is ProgramFilesOrphans));
            Assert.IsFalse(typeof(IJunkCreator).IsAssignableFrom(typeof(ProgramFilesOrphans)));
            Assert.IsInstanceOfType<SteamFactory>(scanners[scanners.Length - 1]);
        }

        [TestMethod]
        public void JunkResultCanIdentifyItsSourceWithoutRequiringAnApplicationScanner()
        {
            var source = new FakeJunkSource();
            var result = new FileSystemJunk(new DirectoryInfo(@"C:\Example"), null!, source);
            Assert.AreSame(source, result.Source);
            Assert.AreEqual("Separate source", result.Source.CategoryName);
        }

        [TestMethod]
        public void SuppliedInfoAddersRetryWhenTheirRequirementsBecomeAvailable()
        {
            var calls = new List<string>();
            var publisher = new FakeInfoAdder(InfoAdderPriority.RunFirst,
                new[] { nameof(ApplicationUninstallerEntry.DisplayName) },
                new[] { nameof(ApplicationUninstallerEntry.Publisher) },
                entry => { calls.Add("publisher"); entry.Publisher = "Publisher"; });
            var name = new FakeInfoAdder(InfoAdderPriority.Normal, Array.Empty<string>(),
                new[] { nameof(ApplicationUninstallerEntry.DisplayName) },
                entry => { calls.Add("name"); entry.DisplayName = "Application"; });
            var manager = new InfoAdderManager(new[] { publisher, name });
            var target = new ApplicationUninstallerEntry();

            manager.AddMissingInformation(target);

            CollectionAssert.AreEqual(new[] { "name", "publisher" }, calls);
            Assert.AreEqual("Application", target.DisplayName);
            Assert.AreEqual("Publisher", target.Publisher);
        }

        private sealed class FakeFactory : IIndependantUninstallerFactory
        {
            public FakeFactory(string name) { DisplayName = name; }
            public int Calls { get; private set; }
            public string DisplayName { get; }
            public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback)
            {
                Calls++;
                callback(new ListGenerationProgress(0, 1, DisplayName));
                return new[] { new ApplicationUninstallerEntry { DisplayName = DisplayName } };
            }
        }

        private sealed class FakeJunkScanner : IJunkCreator
        {
            public int SetupCalls { get; private set; }
            public int ScanCalls { get; private set; }
            public ApplicationUninstallerEntry ScannedTarget { get; private set; } = null!;
            public string CategoryName => "Test";
            public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) => SetupCalls++;
            public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
            {
                ScanCalls++;
                ScannedTarget = target;
                return Array.Empty<IJunkResult>();
            }
        }

        private sealed class FakeJunkSource : IJunkSource
        {
            public string CategoryName => "Separate source";
        }

        private sealed class FakeInfoAdder : IMissingInfoAdder
        {
            private readonly Action<ApplicationUninstallerEntry> _action;
            public FakeInfoAdder(InfoAdderPriority priority, string[] required, string[] produced,
                Action<ApplicationUninstallerEntry> action)
            {
                Priority = priority;
                RequiredValueNames = required;
                CanProduceValueNames = produced;
                _action = action;
            }
            public string[] RequiredValueNames { get; }
            public bool RequiresAllValues => true;
            public bool AlwaysRun => false;
            public string[] CanProduceValueNames { get; }
            public InfoAdderPriority Priority { get; }
            public void AddMissingInformation(ApplicationUninstallerEntry target) => _action(target);
        }
    }
}
