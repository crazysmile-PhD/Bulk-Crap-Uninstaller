using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfRegistryRefreshTests
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [STATestMethod]
    public void SuccessfulRegistrySaveInvalidatesEntryBeforeAnotherMaintenanceAction()
    {
        var entry = new ApplicationUninstallerEntry
        {
            DisplayName = "Synthetic app", IsValid = true, ModifyPath = "old-maintenance.exe",
            RegistryPath = @"HKEY_CURRENT_USER\Software\SyntheticTest"
        };
        var window = CreateWindow("BCU.Wpf.ApplicationMaintenanceWindow", entry);
        try
        {
            var modifyButton = Field(window, "_modify");
            Assert.IsTrue((bool)Property(modifyButton, "IsEnabled"));

            var saveCalled = false;
            Func<Task<string>> save = () =>
            {
                saveCalled = true;
                Assert.IsTrue((bool)Property(window, "RegistryRefreshRequired"));
                Assert.IsFalse((bool)Property(modifyButton, "IsEnabled"));
                return Task.FromResult("synthetic-backup.reg");
            };
            var operation = (Task<string>)Method(window, "SaveAndInvalidateAsync").Invoke(window, new object[] { save });
            Assert.AreEqual("synthetic-backup.reg", operation.GetAwaiter().GetResult());

            Assert.IsTrue(saveCalled);
            Assert.IsTrue((bool)Property(window, "RegistryRefreshRequired"));
            Assert.IsFalse((bool)Property(modifyButton, "IsEnabled"), "The stale maintenance command must not remain executable.");
            Assert.IsFalse((bool)Property(Field(window, "_repair"), "IsEnabled"));
            Assert.IsFalse((bool)Property(Field(window, "_save"), "IsEnabled"));
        }
        finally { Method(window, "Close").Invoke(window, null); }
    }

    [STATestMethod]
    public void UnconfirmedRegistrySaveStillInvalidatesEntry()
    {
        var entry = new ApplicationUninstallerEntry
        {
            DisplayName = "Synthetic app", IsValid = true, ModifyPath = "old-maintenance.exe",
            RegistryPath = @"HKEY_CURRENT_USER\Software\SyntheticTest"
        };
        var window = CreateWindow("BCU.Wpf.ApplicationMaintenanceWindow", entry);
        try
        {
            Func<Task<string>> save = () => Task.FromException<string>(new InvalidOperationException("Synthetic failed write"));
            var operation = (Task<string>)Method(window, "SaveAndInvalidateAsync").Invoke(window, new object[] { save });
            Assert.Throws<InvalidOperationException>(() => operation.GetAwaiter().GetResult());

            Assert.IsTrue((bool)Property(window, "RegistryRefreshRequired"));
            Assert.IsFalse((bool)Property(Field(window, "_modify"), "IsEnabled"));
            Assert.IsFalse((bool)Property(Field(window, "_save"), "IsEnabled"));
        }
        finally { Method(window, "Close").Invoke(window, null); }
    }

    [STATestMethod]
    public void RegistrySaveRefreshesAfterBothSuccessAndFailure()
    {
        foreach (var fails in new[] { false, true })
        {
            var entry = new ApplicationUninstallerEntry { DisplayName = "Synthetic app", IsValid = true, ModifyPath = "old.exe" };
            var refreshes = 0;
            var saveFinished = false;
            Func<Task> refresh = () =>
            {
                Assert.IsTrue(saveFinished, "Refresh must run after the write attempt.");
                refreshes++;
                return Task.CompletedTask;
            };
            var window = CreateWindow("BCU.Wpf.ApplicationMaintenanceWindow", entry, refresh);
            try
            {
                Func<Task<string>> save = () =>
                {
                    saveFinished = true;
                    return fails ? Task.FromException<string>(new InvalidOperationException("write failed")) : Task.FromResult("backup.reg");
                };
                var operation = (Task<string>)Method(window, "SaveAndInvalidateAsync").Invoke(window, new object[] { save });
                if (fails) Assert.Throws<InvalidOperationException>(() => operation.GetAwaiter().GetResult());
                else Assert.AreEqual("backup.reg", operation.GetAwaiter().GetResult());
                Assert.AreEqual(1, refreshes);
                Assert.IsFalse((bool)Property(Field(window, "_modify"), "IsEnabled"));
            }
            finally { Method(window, "Close").Invoke(window, null); }
        }
    }

    [STATestMethod]
    public void PublishedInventoryAndGridUseTheSameGeneration()
    {
        var entry = new ApplicationUninstallerEntry { DisplayName = "New app", IsValid = true };
        var entries = new[] { entry };
        var matches = new HashSet<ApplicationUninstallerEntry> { entry };
        var window = CreateWindow("BCU.Wpf.MainWindow");
        try
        {
            var snapshotType = window.GetType().Assembly.GetType("BCU.Wpf.InventorySnapshot", throwOnError: true);
            var snapshot = Activator.CreateInstance(snapshotType, InstanceMembers, null, new object[] { entries, true, matches }, null);
            Method(window, "PublishInventory").Invoke(window, new[] { snapshot });

            Assert.AreSame(snapshot, Field(window, "_snapshot"));
            Assert.AreSame(entries, Property(window, "_inventory"));
            Assert.AreSame(entries, Property(Field(window, "AppsGrid"), "ItemsSource"));
            Assert.AreSame(matches, Property(window, "_advancedMatches"));
            Assert.IsTrue((bool)Property(window, "_inventoryComplete"));
        }
        finally { Method(window, "Close").Invoke(window, null); }
    }

    [STATestMethod]
    public void FailedRefreshCannotRestoreInventoryFromBeforeRegistryEdit()
    {
        var entry = new ApplicationUninstallerEntry { DisplayName = "Stale app", IsValid = true, UninstallString = "old-uninstall.exe" };
        var window = CreateWindow("BCU.Wpf.MainWindow");
        try
        {
            var grid = Field(window, "AppsGrid");
            var snapshotType = window.GetType().Assembly.GetType("BCU.Wpf.InventorySnapshot", throwOnError: true);
            var snapshot = Activator.CreateInstance(snapshotType, InstanceMembers, null, new object[] { new[] { entry }, true, null }, null);
            SetField(window, "_snapshot", snapshot);
            SetProperty(grid, "ItemsSource", new[] { entry });
            SetProperty(grid, "SelectedItem", entry);
            Assert.AreSame(entry, Property(grid, "SelectedItem"));

            var refreshCalled = false;
            Func<Task<bool>> refresh = () =>
            {
                refreshCalled = true;
                Assert.IsNull(Property(grid, "ItemsSource"), "Stale list must be cleared before rediscovery starts.");
                Assert.AreEqual(0, Count(Property(window, "_inventory")), "Stale inventory must be unavailable before rediscovery starts.");
                return Task.FromResult(false);
            };
            var operation = (Task<bool>)Method(window, "RefreshAfterChangeCoreAsync").Invoke(window, new object[] { refresh });
            Assert.IsFalse(operation.GetAwaiter().GetResult());

            Assert.IsTrue(refreshCalled);
            Assert.IsNull(Property(grid, "ItemsSource"));
            Assert.IsNull(Property(grid, "SelectedItem"));
            Assert.AreEqual(0, Count(Property(window, "_inventory")));
            Assert.IsFalse((bool)Property(Field(window, "UninstallButton"), "IsEnabled"));
        }
        finally { Method(window, "Close").Invoke(window, null); }
    }

    private static object CreateWindow(string type, params object[] args) =>
        Activator.CreateInstance(typeof(AppPreferences).Assembly.GetType(type, throwOnError: true), args);
    private static MethodInfo Method(object target, string name) => target.GetType().GetMethod(name, InstanceMembers)
        ?? throw new MissingMethodException(target.GetType().FullName, name);
    private static object Field(object target, string name) => target.GetType().GetField(name, InstanceMembers)?.GetValue(target)
        ?? throw new MissingFieldException(target.GetType().FullName, name);
    private static void SetField(object target, string name, object value) =>
        (target.GetType().GetField(name, InstanceMembers) ?? throw new MissingFieldException(target.GetType().FullName, name)).SetValue(target, value);
    private static object Property(object target, string name) =>
        (target.GetType().GetProperty(name, InstanceMembers) ?? throw new MissingMemberException(target.GetType().FullName, name)).GetValue(target);
    private static void SetProperty(object target, string name, object value) =>
        (target.GetType().GetProperty(name, InstanceMembers) ?? throw new MissingMemberException(target.GetType().FullName, name)).SetValue(target, value);
    private static int Count(object collection) { var count = 0; foreach (var _ in (IEnumerable)collection) count++; return count; }
}
