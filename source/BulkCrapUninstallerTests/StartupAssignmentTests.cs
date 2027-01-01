using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Properties;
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
            Assert.IsTrue(ServiceEntryFactory.IsApplicationService(ServiceHost.Own, app, windows));
            Assert.IsTrue(ServiceEntryFactory.IsApplicationService(ServiceHost.Shared, app, windows));
            Assert.IsFalse(ServiceEntryFactory.IsApplicationService((ServiceHost)1, app, windows));
            Assert.IsFalse(ServiceEntryFactory.IsApplicationService(ServiceHost.Own, app, string.Empty));
            foreach (var command in new[] { " ", @"c:\WINDOWS\System32\service.exe",
                         @"C:\Apps\..\Windows\System32\service.exe", @"\\host\service.exe",
                         "relative.exe", @"%systemroot%\System32\service.exe", @"%WinDir%\System32\service.exe" })
                Assert.IsFalse(ServiceEntryFactory.IsApplicationService(ServiceHost.Own, command, windows), command);
        }

        [TestMethod]
        public void PaintingServiceRowsOnlyUsesTheSnapshotAndSharedHostsRemainReadOnly()
        {
            var registration = new ServiceRegistration("bcu-fixture", "Example", ServiceHost.Own,
                @"C:\Fixture\example.exe --service", StartMode.Automatic, "Local account");
            var automatic = new ServiceEntry(registration);
            var manual = new ServiceEntry(registration with { Start = StartMode.Manual });
            var shared = new ServiceEntry(registration with { Type = ServiceHost.Shared });
            Assert.IsFalse(automatic.Disabled);
            Assert.IsFalse(manual.Disabled);
            Assert.IsFalse(manual.StartsAutomatically);
            Assert.IsTrue(automatic.StartsAutomatically);
            Assert.IsFalse(shared.CanModify);
            Assert.ThrowsExactly<IOException>(() => shared.Disabled = true);
            Assert.ThrowsExactly<IOException>(shared.Delete);
            registration.Verify(registration);
            Assert.ThrowsExactly<IOException>(() => registration.Verify(registration with { Account = "Replaced" }));
            Assert.ThrowsExactly<IOException>(() => registration.Verify(registration with { Start = StartMode.Disabled }));
            Assert.ThrowsExactly<IOException>(() => registration.Verify(registration with { Type = ServiceHost.Shared }));
            Assert.ThrowsExactly<IOException>(() => registration.Verify(registration with { Command = @"C:\Other\service.exe" }));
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
            CollectionAssert.AreEqual(new[] { Localisation.StartupEntries, Localisation.Startup_ShortName_Task,
                    Localisation.Startup_ShortName_Service },
                StartupManager.CreateDefaultSources().Select(item => item.Name).ToArray());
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

            Assert.HasCount(0, protectedRoot.StartupEntries);
            Assert.HasCount(0, parent.StartupEntries);
            CollectionAssert.AreEqual(new[] { startup }, child.StartupEntries.ToArray());
            CollectionAssert.AreEqual(new[] { startup }, tied.StartupEntries.ToArray());
            Assert.IsFalse(startup.BelongsTo(child));
            Assert.IsFalse(startup.BelongsTo(tied));
        }

        [TestMethod]
        public void SiblingPrefixDoesNotStealStartupFromItsActualParent()
        {
            var parent = new ApplicationUninstallerEntry { DisplayName = "Parent", InstallLocation = @"C:\Apps\Foo" };
            var sibling = new ApplicationUninstallerEntry { DisplayName = "Sibling", InstallLocation = @"C:\Apps\Foo\Bar" };
            var startup = new FakeStartup("Unrelated", @"c:\apps\foo\Barista\launch.exe");

            StartupManager.AssignStartupEntries(new[] { parent, sibling }, new[] { startup }, Array.Empty<string>());

            CollectionAssert.AreEqual(new[] { startup }, parent.StartupEntries.ToArray());
            Assert.HasCount(0, sibling.StartupEntries);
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

            Assert.HasCount(0, protectedRoot.StartupEntries);
        }

        [TestMethod]
        public void MatchingNamesNeverOverrideAConflictingCommandAndRefreshingClearsOldAssignments()
        {
            var real = new ApplicationUninstallerEntry { DisplayName = "Actual", InstallLocation = @"C:\Apps\Product" };
            var other = new ApplicationUninstallerEntry { DisplayName = "Namesake", InstallLocation = @"D:\Apps\Product" };
            var command = new FakeStartup("Namesake", @"C:\Apps\Product\Tools\run.exe");
            var missing = new FakeStartup("Namesake", null);
            var relative = new FakeStartup("Actual", @"Tools\run.exe");
            StartupManager.AssignStartupEntries([real, other], [command, missing, relative], []);
            Assert.AreSame(command, real.StartupEntries.Single());
            Assert.IsTrue(command.BelongsTo(real));
            Assert.IsFalse(command.BelongsTo(other));
            Assert.HasCount(0, other.StartupEntries);
            real.InstallLocation = @"E:\Apps\Product";
            Assert.IsFalse(command.BelongsTo(real));
            StartupManager.AssignStartupEntries([real, other], [], []);
            Assert.HasCount(0, real.StartupEntries);
        }

        [TestMethod]
        public void UninstallerDirectoriesCannotClaimProtectedRootsOrOverrideADeeperInstallation()
        {
            var root = new ApplicationUninstallerEntry { UninstallerLocation = @"C:\Programs" };
            var outer = new ApplicationUninstallerEntry { UninstallerLocation = @"C:\Programs\Company" };
            var inner = new ApplicationUninstallerEntry { InstallLocation = @"C:\Programs\Company\Product" };
            var owned = new FakeStartup("Other", @"C:\Programs\Company\Product\launch.exe");
            var shared = new FakeStartup("Product", @"C:\Programs\shared.exe");
            StartupManager.AssignStartupEntries([root, outer, inner], [shared, owned], [@"C:\Programs"]);
            Assert.HasCount(0, root.StartupEntries);
            Assert.HasCount(0, outer.StartupEntries);
            Assert.AreSame(owned, inner.StartupEntries.Single());
            Assert.IsTrue(owned.BelongsTo(inner));
        }

        [TestMethod]
        public void IndexedAssignmentAgreesWithIndependentLongestDirectoryMatches()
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
            foreach (var app in apps) app.StartupEntries = [];
            foreach (var startup in startups)
            {
                var path = startup.CommandFilePath;
                if (path == null) continue;
                var matches = apps.SelectMany(app => new[] { app.InstallLocation, app.UninstallerLocation }
                    .OfType<string>().Where(folder => !roots.Contains(folder, StringComparer.OrdinalIgnoreCase) &&
                        path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
                    .Select(folder => (app, folder.Length))).ToArray();
                if (matches.Length == 0) continue;
                var length = matches.Max(x => x.Length);
                foreach (var owner in matches.Where(x => x.Length == length).Select(x => x.app).Distinct())
                    owner.StartupEntries = [..owner.StartupEntries, startup];
            }
        }

        private sealed class FakeStartup : StartupEntryBase
        {
            public FakeStartup(string? name, string? path) { ProgramName = name ?? string.Empty; CommandFilePath = path; }
            public override bool Disabled { get; set; }
            internal override void DeleteCore() => throw new NotSupportedException();
            public override bool StillExists() => true;
            public override void CreateBackup(string backupPath) => throw new NotSupportedException();
        }
    }
}
