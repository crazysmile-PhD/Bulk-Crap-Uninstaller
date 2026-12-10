using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public class CleanupOutcomeTests
{
    [TestMethod]
    public async Task FailedDeletionStillRequiresRefreshButDoesNotMarkTargetSuccessful()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Synthetic" };
        var outcome = CreateOutcome(app);
        Assert.IsFalse(Attempted(outcome));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Process(outcome, new FakeJunk(app, true)));

        Assert.IsTrue(Attempted(outcome));
        Assert.AreEqual(0, Processed(outcome).Count);
    }

    [TestMethod]
    public async Task OnlySuccessfulKnownTargetsAreReportedOnce()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Synthetic" };
        var other = new ApplicationUninstallerEntry { DisplayName = "Other" };
        var outcome = CreateOutcome(app);

        await Process(outcome, new FakeJunk(app, false));
        await Process(outcome, new FakeJunk(app, false));
        await Process(outcome, new FakeJunk(other, false));

        Assert.IsTrue(Attempted(outcome));
        CollectionAssert.AreEquivalent(new[] { app }, new List<ApplicationUninstallerEntry>(Processed(outcome)));
    }

    [TestMethod]
    public async Task UnverifiedCommandRequiresRefreshButDoesNotMarkTargetSuccessful()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Synthetic" };
        var outcome = CreateOutcome(app);

        await Process(outcome, new FakeCommand(app));

        Assert.IsTrue(Attempted(outcome));
        Assert.AreEqual(0, Processed(outcome).Count);
    }

    private static object CreateOutcome(ApplicationUninstallerEntry target) => Activator.CreateInstance(
        typeof(AppPreferences).Assembly.GetType("BCU.Wpf.CleanupOutcome", true),
        BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { new[] { target } }, null);

    private static Task Process(object outcome, IJunkResult item) =>
        (Task)outcome.GetType().GetMethod("ProcessAsync").Invoke(outcome, new object[] { item });

    private static bool Attempted(object outcome) => (bool)outcome.GetType().GetProperty("ChangesAttempted").GetValue(outcome);
    private static IReadOnlyCollection<ApplicationUninstallerEntry> Processed(object outcome) =>
        (IReadOnlyCollection<ApplicationUninstallerEntry>)outcome.GetType().GetProperty("ProcessedApplications").GetValue(outcome);

    private sealed class FakeJunk : JunkResultBase
    {
        private readonly bool _fails;
        public FakeJunk(ApplicationUninstallerEntry app, bool fails) : base(app, null) => _fails = fails;
        public override void Backup(string backupDirectory) { }
        public override void Delete() { if (_fails) throw new InvalidOperationException("Synthetic failure"); }
        public override void Open() { }
        public override string GetDisplayName() => "Synthetic candidate";
    }

    private sealed class FakeCommand : RunProcessJunk
    {
        public FakeCommand(ApplicationUninstallerEntry app) : base(app, null, null, "Synthetic") { }
        public override void Delete() { }
    }
}
