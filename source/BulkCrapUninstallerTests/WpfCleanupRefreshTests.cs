using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfCleanupRefreshTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [STATestMethod]
    public void CleanupRefreshesOnceAfterBatchAndCannotReuseOldCandidates()
    {
        foreach (var secondFails in new[] { false, true })
        {
            var firstApp = new ApplicationUninstallerEntry { DisplayName = "First" };
            var secondApp = new ApplicationUninstallerEntry { DisplayName = "Second" };
            var apps = new[] { firstApp, secondApp };
            var first = new FakeJunk(firstApp);
            var second = new FakeJunk(secondApp);
            var later = new FakeJunk(firstApp);
            var attempts = 0;
            var refreshes = 0;
            object window = null;
            Func<Task> refresh = () =>
            {
                Assert.AreEqual(2, attempts, "Refresh must occur after the entire batch, including any failure.");
                Assert.IsTrue((bool)Property(window, "ChangesAttempted"));
                refreshes++;
                return Task.CompletedTask;
            };
            var type = typeof(AppPreferences).Assembly.GetType("BCU.Wpf.CleanupWindow", throwOnError: true);
            window = Activator.CreateInstance(type, apps, apps, false, true, refresh);
            try
            {
                var rowType = type.GetNestedType("CleanupRow", BindingFlags.NonPublic);
                var rows = (IList)Field(window, "_rows");
                foreach (var item in new[] { first, second, later }) rows.Add(Activator.CreateInstance(rowType, item));
                SetField(window, "_scanComplete", true);
                Method(window, "SetBusy").Invoke(window, new object[] { false, null });
                Assert.IsTrue((bool)Property(Field(window, "DeleteButton"), "IsEnabled"));

                var selected = Array.CreateInstance(rowType, 2);
                selected.SetValue(rows[0], 0);
                selected.SetValue(rows[1], 1);
                Func<IJunkResult, Task> delete = item =>
                {
                    attempts++;
                    return secondFails && ReferenceEquals(item, second)
                        ? Task.FromException(new InvalidOperationException("Synthetic failure")) : Task.CompletedTask;
                };
                Process(window, selected, delete);
                Method(window, "SetBusy").Invoke(window, new object[] { false, null });

                Assert.AreEqual(1, refreshes);
                Assert.IsTrue((bool)Property(rows[0], "Processed"));
                Assert.IsTrue((bool)Property(rows[1], "Processed"));
                Assert.IsFalse((bool)Property(Field(window, "DeleteButton"), "IsEnabled"));
                Assert.AreEqual(secondFails ? 1 : 2, Count(Property(window, "ProcessedApplications")));

                var remaining = Array.CreateInstance(rowType, 1);
                remaining.SetValue(rows[2], 0);
                Process(window, remaining, delete);
                Assert.AreEqual(2, attempts, "Candidates from the old scan cannot be processed again.");
                Assert.AreEqual(1, refreshes, "Rejected repeat must not trigger another refresh.");
            }
            finally { Method(window, "Close").Invoke(window, null); }
        }
    }

    private static void Process(object window, Array rows, Func<IJunkResult, Task> delete) =>
        ((Task)Method(window, "ProcessSelectedAsync").Invoke(window, new object[] { rows, delete, null })).GetAwaiter().GetResult();
    private static MethodInfo Method(object target, string name) => target.GetType().GetMethod(name, Members);
    private static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
    private static void SetField(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Property(object target, string name) => target.GetType().GetProperty(name, Members).GetValue(target);
    private static int Count(object collection) { var count = 0; foreach (var _ in (IEnumerable)collection) count++; return count; }

    private sealed class FakeJunk : JunkResultBase
    {
        public FakeJunk(ApplicationUninstallerEntry app) : base(app, null) { }
        public override void Backup(string backupDirectory) { }
        public override void Delete() => throw new InvalidOperationException("Test must not touch the system.");
        public override void Open() { }
        public override string GetDisplayName() => "Synthetic candidate";
    }
}
