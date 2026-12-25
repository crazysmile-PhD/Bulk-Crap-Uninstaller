using System;
using System.Runtime.InteropServices;
using Klocman.WindowsInstaller;

namespace Bcu.Packaging;

internal static class PackageLayout
{
    internal const string Family = "{259B945B-01A2-43CF-9DFC-05D0C5EB5DF0}";
    private const string Legacy = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{f4fef76c-1aa9-441c-af7e-d27f58d898d1}_is1";

    internal static void Configure(InstallerDatabase db, string version, Architecture architecture)
    {
        // AppSearch requires the Signature table even when all lookups
        // read registry values and there are no file signatures to match.
        db.Schema("""
            CREATE TABLE `Icon` (`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`)
            CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`,`VersionMin`,`VersionMax`,`Language`,`Attributes`)
            CREATE TABLE `Signature` (`Signature` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `MinVersion` CHAR(20), `MaxVersion` CHAR(20), `MinSize` LONG, `MaxSize` LONG, `MinDate` LONG, `MaxDate` LONG, `Languages` CHAR(255) PRIMARY KEY `Signature`)
            CREATE TABLE `AppSearch` (`Property` CHAR(72) NOT NULL, `Signature_` CHAR(72) NOT NULL PRIMARY KEY `Property`,`Signature_`)
            CREATE TABLE `RegLocator` (`Signature_` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL, `Name` CHAR(255), `Type` SHORT PRIMARY KEY `Signature_`)
            CREATE TABLE `LaunchCondition` (`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL PRIMARY KEY `Condition`)
            CREATE TABLE `CustomAction` (`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255), `ExtendedType` LONG PRIMARY KEY `Action`)
            """);
        db.Property("ALLUSERS", "1");
        db.Property("LIMITUI", "1");
        db.Property("ARPNOMODIFY", "1");
        db.Property("ARPPRODUCTICON", BcuInstallation.Executable);
        db.Property("ARPURLINFOABOUT", "https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller");
        db.Property("UpgradeCode", Family);
        db.Property("SecureCustomProperties", "BCU_OLD;BCU_NEWER;INSTALLDIR");
        db.Directory("ProgramFiles64Folder", "TARGETDIR", ".");
        db.Directory("ProgramMenuFolder", "TARGETDIR", ".");
        db.Directory("INSTALLDIR", "ProgramFiles64Folder", "BCU|BCUninstaller");

        // A type 51 assignment sets a property in Windows Installer. No script or executable runs.
        db.Add("CustomAction", "Action,Type,Source,Target", "RecordLocation", 51, "ARPINSTALLLOCATION", "[INSTALLDIR]");
        db.Action("RecordLocation", 1100);
        db.Add("Shortcut", "Shortcut,Directory_,Name,Component_,Target,Icon_,WkDir",
            "Launch", "ProgramMenuFolder", "BCU|BCUninstaller", "Application", "Main", BcuInstallation.Executable, "INSTALLDIR");

        // Replace older and same-version builds within the transaction. A failure
        // after InstallInitialize rolls the previous installation back.
        const int includeMaximum = 0x200, detectOnly = 2;
        db.Add("Upgrade", "UpgradeCode,VersionMax,Attributes,ActionProperty", Family, version, includeMaximum, "BCU_OLD");
        db.Add("Upgrade", "UpgradeCode,VersionMin,Attributes,ActionProperty", Family, version, detectOnly, "BCU_NEWER");
        db.Action("FindRelatedProducts", 25);
        db.Action("RemoveExistingProducts", 1501, "BCU_OLD");

        var cpu = architecture == Architecture.Arm64 ? "ARM64" : "AMD64";
        Lookup("OsBuild", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber");
        Lookup("NativeCpu", @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "PROCESSOR_ARCHITECTURE");
        Lookup("PreviousSetup", Legacy, "UninstallString");
        Lookup("PreviousSetup32", Legacy, "UninstallString", view64: false);
        db.Action("AppSearch", 50);
        Require($@"OsBuild >= 26100 AND NativeCpu ~= ""{cpu}""", $"This package requires Windows 11 24H2 or later on {cpu}.");
        Require("NOT BCU_NEWER", "A newer version of BCUninstaller is already installed.");
        Require("NOT PreviousSetup AND NOT PreviousSetup32",
            "Remove the existing BCUninstaller EXE installation in Settings > Apps before installing this MSI. Keep your settings.");
        db.Action("LaunchConditions", 100);

        void Lookup(string property, string path, string value, bool view64 = true)
        {
            const int machine = 2, rawValue = 2, use64BitView = 16;
            db.Add("RegLocator", "Signature_,Root,Key,Name,Type", property, machine, path, value, rawValue | (view64 ? use64BitView : 0));
            db.Add("AppSearch", "Property,Signature_", property, property);
        }

        void Require(string condition, string message) =>
            db.Add("LaunchCondition", "Condition,Description", "Installed OR (" + condition + ")", message);
    }
}
