using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class UninstallAutomationOptionsTests
    {
        [TestMethod]
        public void NsisCommandsUseTheSuppliedAutomationAndHelperOptions()
        {
            var disabled = InfoAdderManager.CreateDefaultInfoAdders(new UninstallAutomationOptions()).OfType<NsisQuietUninstallStringGenerator>().Single();
            var enabled = InfoAdderManager.CreateDefaultInfoAdders(new UninstallAutomationOptions
            {
                Enabled = true, KillStuck = true, HelperExists = true, HelperPath = @"C:\Helpers\Automation.exe"
            }).OfType<NsisQuietUninstallStringGenerator>().Single();
            ApplicationUninstallerEntry Entry() => new() { UninstallerKind = UninstallerType.Nsis, UninstallString = @"C:\App\uninstall.exe" };
            var disabledEntry = Entry();
            var enabledEntry = Entry();

            disabled.AddMissingInformation(disabledEntry);
            enabled.AddMissingInformation(enabledEntry);

            Assert.IsFalse(disabledEntry.QuietUninstallPossible);
            Assert.AreEqual("\"C:\\Helpers\\Automation.exe\" Nsis /K C:\\App\\uninstall.exe", enabledEntry.QuietUninstallString);
        }

        [TestMethod]
        public void InnoAndSteamRespectTheAutomationChoice()
        {
            var off = InfoAdderManager.CreateDefaultInfoAdders(new UninstallAutomationOptions()).ToArray();
            var on = InfoAdderManager.CreateDefaultInfoAdders(new UninstallAutomationOptions { Enabled = true }).ToArray();
            ApplicationUninstallerEntry Inno() => new() { UninstallerKind = UninstallerType.InnoSetup, UninstallString = @"C:\App\unins000.exe" };
            ApplicationUninstallerEntry Steam() => new() { UninstallerKind = UninstallerType.Steam, RatingId = "steam 42", UninstallString = "original" };
            var innoOff = Inno();
            var innoOn = Inno();
            var steamOff = Steam();
            var steamOn = Steam();

            off.OfType<InnoSetupQuietUninstallStringGenerator>().Single().AddMissingInformation(innoOff);
            on.OfType<InnoSetupQuietUninstallStringGenerator>().Single().AddMissingInformation(innoOn);
            off.OfType<GenerateSteamHelperStrings>().Single().AddMissingInformation(steamOff);
            on.OfType<GenerateSteamHelperStrings>().Single().AddMissingInformation(steamOn);

            Assert.IsFalse(innoOff.QuietUninstallPossible);
            StringAssert.Contains(innoOn.QuietUninstallString, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
            Assert.AreEqual("original", steamOff.UninstallString);
            Assert.IsFalse(steamOff.QuietUninstallPossible);
            StringAssert.Contains(steamOn.UninstallString, " uninstall 42");
            StringAssert.Contains(steamOn.QuietUninstallString, " uninstall /silent 42");
        }
    }
}
