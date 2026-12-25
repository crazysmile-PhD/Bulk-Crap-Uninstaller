using System;
using System.Runtime.InteropServices;
using Bcu.Packaging;
using Klocman.WindowsInstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class PackageBuilderTests
{
    [TestMethod]
    public void OnlyTheMatchingArchitectureCanOwnAnExecutableComponent()
    {
        Assert.IsTrue(Guid.TryParseExact(BcuInstallation.Component(Architecture.X64), "B", out var x64));
        Assert.IsTrue(Guid.TryParseExact(BcuInstallation.Component(Architecture.Arm64), "B", out var arm));
        Assert.AreNotEqual(x64, arm);
        Assert.Throws<PlatformNotSupportedException>(() => BcuInstallation.Component(Architecture.X86));
    }

    [TestMethod]
    public void AComponentSurvivesAReorderedBuildButNotAChangeOfPathOrArchitecture()
    {
        const string path = @"zh-Hant\BCUninstaller.resources.dll";
        var id = Payload.ComponentId(Architecture.Arm64, path);
        Assert.AreEqual(id, Payload.ComponentId(Architecture.Arm64, path.ToUpperInvariant()));
        Assert.AreNotEqual(id, Payload.ComponentId(Architecture.X64, path));
        Assert.AreNotEqual(id, Payload.ComponentId(Architecture.Arm64, @"zh-Hans\BCUninstaller.resources.dll"));
    }

    [TestMethod]
    [DataRow(@"..\..\..\publish\win-x64\BCU-console.exe", true)]
    [DataRow(@"folder with spaces\file.dll", true)]
    [DataRow("file\r\n.Set DiskDirectoryTemplate=.", false)]
    [DataRow("%variable%.exe", false)]
    [DataRow("bad\".dll", false)]
    [DataRow("C:\\anything.exe", false)]
    [DataRow("", false)]
    public void CabinetInputCannotIntroduceDirectives(string path, bool allowed) =>
        Assert.AreEqual(allowed, Payload.IsSafeSource(path));
}
