using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;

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
                report => nestedReports.Add(report.Inner != null), new[] { enabled }, _ => { });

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
                report => { if (report.Inner != null) throw new OperationCanceledException(); }, new[] { source }, _ => { }));
        }

        [TestMethod]
        public void DiscoveryReportsSourceErrorsAndContinuesWithOtherSources()
        {
            var failure = new InvalidOperationException("Synthetic failure");
            var errors = new List<Exception>();
            var sources = new IIndependantUninstallerFactory[] { new ThrowingFactory(failure), new FakeFactory("Survivor") };

            var results = ApplicationUninstallerFactory.GetMiscUninstallerEntries(_ => { }, sources, errors.Add);

            Assert.AreEqual(1, errors.Count);
            Assert.AreSame(failure, errors[0]);
            Assert.AreEqual("Survivor", results.Single().DisplayName);
        }

        [TestMethod]
        public void RetiredUninstallerIdCannotBeMistakenForAnotherKind()
        {
            Assert.AreEqual(nameof(UninstallerType.WindowsFeature), Enum.GetName((UninstallerType)7));
            Assert.IsFalse(Enum.IsDefined((UninstallerType)8));
            Assert.AreEqual(nameof(UninstallerType.StoreApp), Enum.GetName((UninstallerType)9));
            Assert.AreEqual(nameof(UninstallerType.PowerShell), Enum.GetName((UninstallerType)13));
        }

        [TestMethod]
        public void BuiltInIndependentSourcesKeepTheirMergeOrder()
        {
            var actual = ApplicationUninstallerFactory.CreateDefaultIndependentFactories(new ApplicationDiscoveryOptions()).Select(x => x.GetType()).ToArray();
            var expected = new[]
            {
                typeof(ChocolateyFactory), typeof(OculusFactory), typeof(PredefinedFactory),
                typeof(ScoopFactory), typeof(ScriptFactory), typeof(SteamFactory),
                typeof(StoreAppFactory), typeof(WindowsFeatureFactory)
            };
            CollectionAssert.AreEqual(expected, actual);
        }

        [TestMethod]
        public void BuiltInIndependentSourcesFollowTheExplicitScanOptions()
        {
            var options = new ApplicationDiscoveryOptions
            {
                ScanChocolatey = false, ScanOculus = false, ScanPreDefined = false, ScanScoop = false,
                ScanStoreApps = false, ScanWinFeatures = false, ScanSteam = true
            };
            var sources = ApplicationUninstallerFactory.CreateDefaultIndependentFactories(options).Select(x => x.GetType()).ToArray();
            CollectionAssert.AreEqual(new[] { typeof(SteamFactory) }, sources);
        }

        [TestMethod]
        public void DiscoveryRejectsMissingCustomDirectoryChoicesBeforeScanning()
        {
            var options = new ApplicationDiscoveryOptions { CustomProgramFiles = null! };
            Assert.Throws<ArgumentException>(() => ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, options, _ => { }));
        }

        [TestMethod]
        public void SkippedDirectoryDoesNotEnumerateInstalledApplications()
        {
            var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Windows-Synthetic"));
            var entries = new[] { new ApplicationUninstallerEntry() }
                .Where(_ => throw new AssertFailedException("A skipped directory should not enumerate applications."));

            Assert.IsEmpty(DirectoryFactory.TryCreateFromDirectory(directory, entries, Array.Empty<string>()).ToArray());
        }

        [TestMethod]
        public void DirectorySettingsAreCapturedForEachScan()
        {
            var settings = new Settings { FoldersAutoDetect = true, FoldersScanRemovable = false,
                ScanRegistry = false, ScanDrives = true, QuietAutomatization = true, QuietAutomatizationKillStuck = false };
            var first = DesktopDiscoverySettings.Capture(settings, null);
            settings.FoldersAutoDetect = false;
            settings.FoldersScanRemovable = true;
            settings.ScanRegistry = true;
            settings.ScanDrives = false;
            settings.QuietAutomatization = false;
            settings.QuietAutomatizationKillStuck = true;
            var second = DesktopDiscoverySettings.Capture(settings, null);

            Assert.IsTrue(first.AutoDetectCustomProgramFiles);
            Assert.IsFalse(first.AutoDetectScanRemovable);
            Assert.IsFalse(first.ScanRegistry);
            Assert.IsTrue(first.ScanDrives);
            Assert.IsTrue(first.Automation.Enabled);
            Assert.IsFalse(first.Automation.KillStuck);
            Assert.IsFalse(second.AutoDetectCustomProgramFiles);
            Assert.IsTrue(second.AutoDetectScanRemovable);
            Assert.IsTrue(second.ScanRegistry);
            Assert.IsFalse(second.ScanDrives);
            Assert.IsFalse(second.Automation.Enabled);
            Assert.IsTrue(second.Automation.KillStuck);
        }

        [TestMethod]
        public void CustomDirectoriesAreCopiedWhenScanOptionsAreCaptured()
        {
            var settings = new Settings { FoldersCustomProgramDirs = "  \"C:\\Synthetic\\Shared\"  \r\n D:\\Applications " };
            var snapshot = DesktopDiscoverySettings.Capture(settings, null);
            settings.FoldersCustomProgramDirs = @"C:\Synthetic\Changed";
            CollectionAssert.AreEqual(new[] { @"C:\Synthetic\Shared", @"D:\Applications" }, snapshot.CustomProgramFiles.ToArray());
        }

        [TestMethod]
        public void DesktopSettingsSelectTheCorrespondingDiscoverySources()
        {
            var settings = new Settings
            {
                ScanRegistry = false, ScanDrives = true, ScanPreDefined = false, ScanSteam = true,
                ScanStoreApps = false, ScanOculus = true, ScanWinFeatures = false,
                ScanChocolatey = false, ScanScoop = true
            };
            var options = DesktopDiscoverySettings.Capture(settings, null);
            CollectionAssert.AreEqual(new[] { false, true, false, true, false, true, false, false, true },
                new[] { options.ScanRegistry, options.ScanDrives, options.ScanPreDefined, options.ScanSteam,
                    options.ScanStoreApps, options.ScanOculus, options.ScanWinFeatures,
                    options.ScanChocolatey, options.ScanScoop });
        }

        [TestMethod]
        public void JunkScanUsesSuppliedScanners()
        {
            var target = new ApplicationUninstallerEntry { DisplayName = "Test application" };
            var scanner = new FakeJunkScanner();
            var results = JunkManager.FindJunk(new[] { target }, new[] { target }, _ => { }, new[] { scanner }, _ => { }).ToList();

            Assert.AreEqual(0, results.Count);
            Assert.AreEqual(1, scanner.SetupCalls);
            Assert.AreEqual(1, scanner.ScanCalls);
            Assert.AreSame(target, scanner.ScannedTarget);
        }

        [TestMethod]
        public void JunkScanReportsScannerErrorsAndContinues()
        {
            var target = new ApplicationUninstallerEntry { DisplayName = "Test application" };
            var failure = new InvalidOperationException("Synthetic scanner failure");
            var reported = new List<Exception>();
            var next = new FakeJunkScanner();
            var scanners = new IJunkCreator[] { new ThrowingJunkScanner(failure), next };

            JunkManager.FindJunk(new[] { target }, new[] { target }, _ => { }, scanners, reported.Add).ToList();

            Assert.AreEqual(1, reported.Count);
            Assert.AreSame(failure, reported[0]);
            Assert.AreEqual(1, next.ScanCalls);
        }

        [TestMethod]
        public void JunkScanCancellationStopsBeforeTheNextScanner()
        {
            var target = new ApplicationUninstallerEntry { DisplayName = "Test application" };
            var cancellation = new OperationCanceledException();
            var reported = new List<Exception>();
            var next = new FakeJunkScanner();
            var scanners = new IJunkCreator[] { new ThrowingJunkScanner(cancellation), next };

            var error = Assert.Throws<OperationCanceledException>(() =>
                JunkManager.FindJunk(new[] { target }, new[] { target }, _ => { }, scanners, reported.Add).ToList());

            Assert.AreSame(cancellation, error);
            Assert.HasCount(0, reported);
            Assert.AreEqual(0, next.ScanCalls);
        }

        [TestMethod]
        public void OrdinaryJunkScanDoesNotIncludeOrphanDirectoryScanner()
        {
            var scanners = JunkManager.CreateDefaultJunkScanners(Array.Empty<string>()).ToArray();
            Type[] expected =
            [
                typeof(AppCompatFlagScanner), typeof(AudioPolicyConfigScanner), typeof(ComScanner),
                typeof(DebugTracingScanner), typeof(EventLogScanner), typeof(FirewallRuleScanner),
                typeof(HeapLeakDetectionScanner), typeof(RegisteredApplicationsFinder), typeof(SoftwareRegKeyScanner),
                typeof(TracingScanner), typeof(UninstallerKeySearcher), typeof(UserAssistScanner), typeof(ShortcutJunk),
                typeof(StartupJunk), typeof(CommonDriveJunkScanner), typeof(InstallLocationScanner),
                typeof(SpecificUninstallerKindScanner), typeof(UninstallerLocationScanner), typeof(WerScanner),
                typeof(SteamFactory)
            ];
            CollectionAssert.AreEquivalent(expected, scanners.Select(x => x.GetType()).ToArray());
            Assert.IsNull(typeof(IJunkResult).GetMethod("Delete"));
            Assert.IsFalse(scanners.Any(x => x is ProgramFilesOrphans));
            Assert.IsFalse(typeof(IJunkCreator).IsAssignableFrom(typeof(ProgramFilesOrphans)));
            Assert.IsInstanceOfType<SteamFactory>(scanners[scanners.Length - 1]);
        }

        [TestMethod]
        public void JunkResultCanIdentifyItsSourceWithoutRequiringAnApplicationScanner()
        {
            var source = new FakeJunkSource();
            var result = new FileSystemJunk(new DirectoryInfo(@"C:\Example"), null, source);
            Assert.AreSame(source, result.Source);
            Assert.AreEqual("Separate source", result.Source?.CategoryName);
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

        private sealed class ThrowingFactory : IIndependantUninstallerFactory
        {
            private readonly Exception _failure;
            public ThrowingFactory(Exception failure) => _failure = failure;
            public string DisplayName => "Failing source";
            public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback) => throw _failure;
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

        private sealed class ThrowingJunkScanner : IJunkCreator
        {
            private readonly Exception _failure;
            public ThrowingJunkScanner(Exception failure) => _failure = failure;
            public string CategoryName => "Failing scanner";
            public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) { }
            public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target) => throw _failure;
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
