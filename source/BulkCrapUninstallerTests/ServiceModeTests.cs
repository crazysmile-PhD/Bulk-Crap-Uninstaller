#nullable enable
using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Startup.Service;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-38")]
public sealed class ServiceModeTests
{
    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void TogglingAServiceTwiceRestoresItsExactMode(int initial)
    {
        var registration = Registration((StartMode)initial);
        var calls = 0;
        var service = new ServiceEntry(registration, (reviewed, mode) =>
        {
            Assert.AreEqual(registration, reviewed);
            calls++;
            return registration = reviewed with { Start = mode };
        });
        Assert.AreEqual(initial == (int)StartMode.Disabled, service.Disabled);
        service.Disabled = !service.Disabled;
        Assert.AreNotEqual((StartMode)initial, service.Mode);
        service.Disabled = !service.Disabled;
        Assert.AreEqual((StartMode)initial, service.Mode);
        Assert.AreEqual(2, calls);
    }

    private static ServiceRegistration Registration(StartMode start) =>
        new("bcu-fixture", "Fixture", ServiceHost.Own, @"C:\Apps\Fixture\service.exe", start, "Fixture");

    [TestMethod]
    public void AllModesHaveDistinctLabelsAndExplicitStateTransitions()
    {
        var service = new ServiceEntry(Registration(StartMode.Disabled), (current, mode) => current with { Start = mode });
        var labels = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var mode in new[] { StartMode.Manual, StartMode.Automatic, StartMode.Disabled })
        {
            service.SetMode(mode);
            Assert.AreEqual(mode, service.Mode);
            Assert.AreEqual(mode == StartMode.Automatic, service.StartsAutomatically);
            Assert.AreEqual(mode == StartMode.Disabled, service.Disabled);
            Assert.IsTrue(labels.Add(BulkCrapUninstaller.Forms.StartupManagerWindow.StatusText(service)));
        }
    }

    [TestMethod]
    public void ARejectedChangeDoesNotLoseThePreviousModeOrEnableSharedHosts()
    {
        var service = new ServiceEntry(Registration(StartMode.Manual), (_, _) => throw new IOException());
        Assert.ThrowsExactly<IOException>(() => service.SetMode(StartMode.Disabled));
        Assert.AreEqual(StartMode.Manual, service.Mode);
        var shared = new ServiceEntry(Registration(StartMode.Automatic) with { Type = ServiceHost.Shared },
            (_, _) => throw new AssertFailedException());
        Assert.ThrowsExactly<IOException>(() => shared.SetMode(StartMode.Manual));
        Assert.AreEqual(StartMode.Automatic, shared.Mode);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => service.SetMode((StartMode)9));
    }
}
