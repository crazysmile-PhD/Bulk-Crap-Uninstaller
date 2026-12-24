using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Startup;
using UninstallTools.Startup.Service;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class StartupAssignmentTests
    {
        [TestMethod]
        public void ServiceDiscoveryKeepsApplicationProcessesAndExcludesSystemCommands()
        {
            const string app = @"C:\Apps\Example\service.exe";
            const string windows = @"C:\Windows";
            Assert.IsTrue(ServiceEntryFactory.IsApplicationService("Own Process", app, windows));
            Assert.IsTrue(ServiceEntryFactory.IsApplicationService("Share Process", app, windows));
            Assert.IsFalse(ServiceEntryFactory.IsApplicationService("Kernel Driver", app, windows));
            Assert.IsFalse(ServiceEntryFactory.IsApplicationService("Own Process", app, string.Empty));
            foreach (var command in new[] { " ", @"c:\WINDOWS\System32\service.exe",
                         @"%systemroot%\System32\service.exe", @"%WinDir%\System32\service.exe" })
                Assert.IsFalse(ServiceEntryFactory.IsApplicationService("Own Process", command, windows), command);
        }

        [TestMethod]
        public void StartupDiscoveryUsesOnlyTheSuppliedSourcesAndErrorHandler()
        {
            var failure = new InvalidOperationException("Synthetic startup error");
            var startup = new FakeStartup("Synthetic", @"C:\Synthetic\program.exe");
            var source = new StartupDiscoverySource("Synthetic source", report =>
            {
                report(failure);
                return new[] { startup };
            });
            var options = new ApplicationDiscoveryOptions { StartupSources = new[] { source } };
            var reported = new List<Exception>();

            var entries = StartupManager.GetAllStartupItems(options.StartupSources, reported.Add).ToArray();

            CollectionAssert.AreEqual(new[] { startup }, entries);
            Assert.AreSame(failure, reported.Single());
            Assert.AreEqual(4, StartupManager.CreateDefaultSources().Count);
        }

        [TestMethod]
        public void SharedProgramRootsStayProtectedAndDeepestMatchesWinWithTies()
        {
            var roots = new[] { @"C:\Shared" };
            var protectedRoot = new ApplicationUninstallerEntry { DisplayName = "Shared", InstallLocation = @"C:\Shared" };
            var parent = new ApplicationUninstallerEntry { DisplayName = "Parent", InstallLocation = @"C:\Apps\Parent" };
            var child = new ApplicationUninstallerEntry { DisplayName = "Child", InstallLocation = @"C:\Apps\Parent\Child" };
            var tied = new ApplicationUninstallerEntry { DisplayName = "Same depth", InstallLocation = @"C:\Apps\Parent\Child" };
            var startup = new FakeStartup("Unrelated", @"C:\Apps\Parent\Child\launch.exe");
            var rootStartup = new FakeStartup("Other", @"C:\Shared\launch.exe");

            StartupManager.AssignStartupEntries(new[] { protectedRoot, parent, child, tied }, new[] { startup, rootStartup }, roots);

            Assert.IsNull(protectedRoot.StartupEntries);
            Assert.IsNull(parent.StartupEntries);
            CollectionAssert.AreEqual(new[] { startup }, child.StartupEntries.ToArray());
            CollectionAssert.AreEqual(new[] { startup }, tied.StartupEntries.ToArray());
        }

        [TestMethod]
        public void SiblingPrefixDoesNotStealStartupFromItsActualParent()
        {
            var parent = new ApplicationUninstallerEntry { DisplayName = "Parent", InstallLocation = @"C:\Apps\Foo" };
            var sibling = new ApplicationUninstallerEntry { DisplayName = "Sibling", InstallLocation = @"C:\Apps\Foo\Bar" };
            var startup = new FakeStartup("Unrelated", @"c:\apps\foo\Barista\launch.exe");

            StartupManager.AssignStartupEntries(new[] { parent, sibling }, new[] { startup }, Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { startup }, parent.StartupEntries.ToArray());
            Assert.IsNull(sibling.StartupEntries);
        }

        [TestMethod]
        public void EquivalentNormalizedPathsRemainTied()
        {
            var first = new ApplicationUninstallerEntry { DisplayName = "First", InstallLocation = @"C:\Apps\Foo\" };
            var second = new ApplicationUninstallerEntry { DisplayName = "Second", InstallLocation = @"C:\Apps\Other\..\Foo" };
            var startup = new FakeStartup("Unrelated", @"C:\Apps\Foo\launch.exe");

            StartupManager.AssignStartupEntries(new[] { first, second }, new[] { startup }, Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { startup }, first.StartupEntries.ToArray());
            CollectionAssert.AreEqual(new[] { startup }, second.StartupEntries.ToArray());
        }

        [TestMethod]
        public void NormalizedProgramRootRemainsProtected()
        {
            var protectedRoot = new ApplicationUninstallerEntry { DisplayName = "Protected", InstallLocation = @"C:\Apps\Other\..\Shared\" };
            var startup = new FakeStartup("Unrelated", @"C:\Apps\Shared\launch.exe");

            StartupManager.AssignStartupEntries(new[] { protectedRoot }, new[] { startup }, [@"C:\Apps\Shared"]);

            Assert.IsNull(protectedRoot.StartupEntries);
        }

        [TestMethod]
        public void AssignmentAgreesWithPreviousMatchingAcrossVariedInputs()
        {
            var roots = new[] { @"C:\Shared", @"C:\Apps\Protected" };
            for (var seed = 0; seed < 30; seed++)
            {
                ApplicationUninstallerEntry[] CreateApps() => Enumerable.Range(0, 18).Select(i => new ApplicationUninstallerEntry
                {
                    DisplayName = $"App {(i + seed) % 8} {i % 3}.0",
                    InstallLocation = i % 7 == 0 ? roots[i % 2] : i % 9 == 0 ? null : $@"C:\Apps\Group{(i + seed) % 5}\App{i % 4}",
                    UninstallerLocation = i % 4 == 0 ? null : $@"D:\Uninstall\Group{(i + seed) % 5}\App{i % 3}"
                }).ToArray();
                var startups = Enumerable.Range(0, 25).Select(i => new FakeStartup(
                    i % 5 == 0 ? $"App {(i + seed) % 8}" : i % 7 == 0 ? null : "Unrelated",
                    i % 11 == 0 ? null : i % 3 == 0
                        ? $@"D:\Uninstall\Group{(i + seed) % 5}\App{i % 3}\run.exe"
                        : $@"C:\Apps\Group{(i + seed) % 5}\App{i % 4}\run.exe")).ToArray();
                var existing = new FakeStartup("existing", null);
                var expected = CreateApps();
                var actual = CreateApps();
                foreach (var entry in expected.Concat(actual)) entry.StartupEntries = new[] { existing };

                ReferenceAssign(expected, startups, roots);
                StartupManager.AssignStartupEntries(actual, startups, roots);

                for (var i = 0; i < actual.Length; i++)
                    CollectionAssert.AreEqual(expected[i].StartupEntries.ToArray(), actual[i].StartupEntries.ToArray(), $"seed {seed}, item {i}");
            }
        }

        private static void ReferenceAssign(ApplicationUninstallerEntry[] apps, FakeStartup[] startups, string[] roots)
        {
            foreach (var app in apps)
            {
                var positives = startups.Where(startup =>
                {
                    if (startup.ProgramNameTrimmed?.Equals(app.DisplayNameTrimmed, StringComparison.OrdinalIgnoreCase) == true) return true;
                    if (startup.CommandFilePath == null) return false;
                    var install = app.InstallLocation;
                    if (app.IsInstallLocationValid(roots) && startup.CommandFilePath.StartsWith(install, StringComparison.OrdinalIgnoreCase) &&
                        !apps.Where(x => x.IsInstallLocationValid(roots)).Select(x => x.InstallLocation)
                            .Where(x => startup.CommandFilePath.StartsWith(x, StringComparison.OrdinalIgnoreCase)).Any(x => x.Length > install.Length)) return true;
                    var uninstall = app.UninstallerLocation;
                    return !string.IsNullOrEmpty(uninstall) && startup.CommandFilePath.StartsWith(uninstall, StringComparison.OrdinalIgnoreCase) &&
                           !apps.Where(x => !string.IsNullOrEmpty(x.UninstallerLocation)).Select(x => x.UninstallerLocation)
                               .Where(x => startup.CommandFilePath.StartsWith(x, StringComparison.OrdinalIgnoreCase)).Any(x => x.Length > uninstall.Length);
                }).Cast<StartupEntryBase>().ToList();
                if (positives.Count > 0) app.StartupEntries = positives;
            }
        }

        private sealed class FakeStartup : StartupEntryBase
        {
            public FakeStartup(string? name, string? path) { ProgramNameTrimmed = name; CommandFilePath = path; }
            public override bool Disabled { get; set; }
            internal override void DeleteCore() => throw new NotSupportedException();
            public override bool StillExists() => true;
            public override void CreateBackup(string backupPath) => throw new NotSupportedException();
        }
    }
}
