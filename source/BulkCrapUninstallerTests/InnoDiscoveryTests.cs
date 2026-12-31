#nullable enable
using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-61")]
public sealed class InnoDiscoveryTests
{
    [TestMethod]
    [DataRow(true, true, "", null)]
    [DataRow(false, true, "", null)]
    [DataRow(true, false, "", null)]
    [DataRow(true, true, " /custom", null)]
    [DataRow(true, true, "", "vendor.exe /quiet")]
    public void DiscoveringTheInstallerLateMatchesAKnownTypeInOnePass(bool generate,
        bool hasData, string arguments, string? vendor)
    {
        var dir = Directory.CreateTempSubdirectory("bcu-inno-");
        try
        {
            var path = Path.Combine(dir.FullName, "unins012.exe");
            File.WriteAllText(path, string.Empty);
            if (hasData) File.WriteAllText(Path.ChangeExtension(path, ".dat"), string.Empty);
            var command = $"\"{path}\"{arguments}";
            var kind = hasData ? UninstallerType.InnoSetup : UninstallerType.Unknown;
            var manager = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(generate, default, loadIcons: false));
            var known = new ApplicationUninstallerEntry { UninstallString = command, QuietUninstallString = vendor, UninstallerKind = kind };
            var detected = new ApplicationUninstallerEntry { UninstallString = command, QuietUninstallString = vendor };
            manager.AddMissingInformation(known, msiProducts: []);
            manager.AddMissingInformation(detected, msiProducts: []);
            Assert.AreEqual(kind, detected.UninstallerKind);
            Assert.AreEqual(command, detected.UninstallString);
            Assert.AreEqual(vendor ?? (generate && hasData && string.IsNullOrEmpty(arguments)
                ? command + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART" : null), detected.QuietUninstallString);
            Assert.AreEqual(known.QuietUninstallString, detected.QuietUninstallString);
            Assert.AreEqual(known.QuietUninstallPossible, detected.QuietUninstallPossible);
            manager.AddMissingInformation(detected, msiProducts: []);
            Assert.AreEqual(known.QuietUninstallString, detected.QuietUninstallString);
        }
        finally { dir.Delete(true); }
    }
}
