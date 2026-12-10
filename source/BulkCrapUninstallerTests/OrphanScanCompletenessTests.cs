using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public class OrphanScanCompletenessTests
{
    [TestMethod]
    public void RootDiscoveryReportsAFileButIgnoresMissingDirectories()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-roots-");
        try
        {
            var file = Path.Combine(root.FullName, "not-a-directory.txt");
            var missing = Path.Combine(root.FullName, "missing-directory");
            File.WriteAllText(file, "fixture");
            var errors = new List<Exception>();

            var roots = UninstallToolsGlobalConfig.GetProgramFilesDirectories(new[] { file, missing }, errors.Add);

            Assert.IsTrue(errors.Any(error => error.Message.Contains(file, StringComparison.OrdinalIgnoreCase)),
                "An invalid program-files root must be reported.");
            Assert.IsFalse(errors.Any(error => error.Message.Contains(missing, StringComparison.OrdinalIgnoreCase)),
                "A missing optional directory is not an access failure.");
            Assert.IsFalse(roots.Any(directory => string.Equals(directory.FullName, file, StringComparison.OrdinalIgnoreCase)));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void UnreadableRootIsReportedAndOtherRootsAreStillScanned()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            var healthyRoot = root.CreateSubdirectory("healthy");
            var candidate = healthyRoot.CreateSubdirectory("FictionalProduct");
            File.WriteAllText(Path.Combine(candidate.FullName, "data.txt"), "fixture");
            var blockedRoot = root.CreateSubdirectory("blocked");
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();

            var results = scanner.FindAllJunk(new[] { blockedRoot, healthyRoot }, directory =>
            {
                if (directory.FullName == blockedRoot.FullName) throw new UnauthorizedAccessException("Synthetic access denial");
                return directory.GetDirectories();
            }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, blockedRoot.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(results.Any(item => string.Equals(item.Path.FullName, candidate.FullName, StringComparison.OrdinalIgnoreCase)),
                "An inaccessible root must not suppress results from other roots.");
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void UnreadableChildIsReportedAndSiblingsAreStillScanned()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            var blocked = root.CreateSubdirectory("blocked-product");
            var healthy = root.CreateSubdirectory("healthy-product");
            File.WriteAllText(Path.Combine(healthy.FullName, "data.txt"), "fixture");
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();

            var results = scanner.FindAllJunk(new[] { root }, null, (directory, search) =>
            {
                if (directory.FullName == blocked.FullName) throw new UnauthorizedAccessException("Synthetic access denial");
                return directory.GetFiles("*", search);
            }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, blocked.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(results.Any(item => string.Equals(item.Path.FullName, healthy.FullName, StringComparison.OrdinalIgnoreCase)),
                "One unreadable child must not suppress other candidates in the same root.");
        }
        finally { root.Delete(true); }
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OrphanResultsAreDeletableOnlyWhenScanHasNoWarnings(bool hasWarning)
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Synthetic" };
        var type = typeof(AppPreferences).Assembly.GetType("BCU.Wpf.CleanupWindow", throwOnError: true);
        var window = Activator.CreateInstance(type, new[] { app }, Array.Empty<ApplicationUninstallerEntry>(), true, true);
        try
        {
            var candidate = new FakeJunk(app);
            var warnings = hasWarning ? new[] { "Unable to read a directory" } : Array.Empty<string>();
            Method(window, "ApplyScanResult").Invoke(window, new object[] { new IJunkResult[] { candidate }, warnings });
            Method(window, "SetBusy").Invoke(window, new object[] { false, null });

            Assert.AreEqual(!hasWarning, (bool)Field(window, "_scanComplete"));
            Assert.AreEqual(!hasWarning, (bool)Property(Field(window, "DeleteButton"), "IsEnabled"));
            if (hasWarning)
                StringAssert.Contains((string)Property(Field(window, "StatusText"), "Text"), warnings[0], StringComparison.Ordinal);
        }
        finally { Method(window, "Close").Invoke(window, null); }
    }

    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static MethodInfo Method(object target, string name) => target.GetType().GetMethod(name, Members);
    private static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
    private static object Property(object target, string name) => target.GetType().GetProperty(name, Members).GetValue(target);

    private sealed class FakeJunk : JunkResultBase
    {
        public FakeJunk(ApplicationUninstallerEntry app) : base(app, null) { }
        public override void Backup(string backupDirectory) { }
        public override void Delete() => throw new InvalidOperationException("Test must not touch the system.");
        public override void Open() { }
        public override string GetDisplayName() => "Synthetic candidate";
    }
}
