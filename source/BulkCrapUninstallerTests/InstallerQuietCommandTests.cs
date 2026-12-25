#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class InstallerQuietCommandTests
{
    [TestMethod]
    [DataRow(UninstallerType.Nsis, "/S")]
    [DataRow(UninstallerType.InnoSetup, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART")]
    public void OnlyOptedInScansAddNativeQuietFlags(UninstallerType type, string flags)
    {
        var entry = new ApplicationUninstallerEntry
        {
            UninstallerKind = type, UninstallString = "\"C:\\App Suite\\uninstall.exe\""
        };
        foreach (var enabled in new[] { false, true })
        {
            var generator = InfoAdderManager.CreateDefaultInfoAdders(enabled).OfType<InstallerQuietCommand>().Single();
            generator.AddMissingInformation(entry);
            Assert.AreEqual(enabled, entry.QuietUninstallPossible);
        }
        Assert.AreEqual($"\"C:\\App Suite\\uninstall.exe\" {flags}", entry.QuietUninstallString);
        Assert.AreEqual("\"C:\\App Suite\\uninstall.exe\"", entry.UninstallString);
    }

    [TestMethod]
    [DataRow(UninstallerType.Nsis)]
    [DataRow(UninstallerType.InnoSetup)]
    public void KeepVendorCommandsAndNeverDropArguments(UninstallerType type)
    {
        var generator = new InstallerQuietCommand(true);
        var entry = new ApplicationUninstallerEntry
        {
            UninstallerKind = type, UninstallString = @"C:\App\uninstall.exe", QuietUninstallString = "vendor --silent"
        };
        generator.AddMissingInformation(entry);
        Assert.AreEqual("vendor --silent", entry.QuietUninstallString);
        foreach (var command in new[] { @"C:\App\uninstall.exe /profile 3", "cmd.exe", @"C:\App\script.cmd",
                     "\"C:\\App\\uninstall.exe\" /K", @"C:\App\uninstall.exe --msedge-beta --uninstall" })
        {
            var custom = new ApplicationUninstallerEntry { UninstallerKind = type, UninstallString = command };
            generator.AddMissingInformation(custom);
            Assert.IsFalse(custom.QuietUninstallPossible, command);
        }
    }

    [TestMethod]
    public void TheNormalInventoryDoesNotInspectUnknownUninstallerBinaries()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "uninstall.exe");
            var data = new byte[1024];
            "MZ"u8.CopyTo(data);
            var header = data.AsSpan(512, 28);
            header[0] = 1;
            BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 0xdeadbeef);
            "NullsoftInst"u8.CopyTo(header[8..]);
            BinaryPrimitives.WriteUInt32LittleEndian(header[24..], 256);
            File.WriteAllBytes(path, data);
            var app = new ApplicationUninstallerEntry { UninstallString = $"\"{path}\"", IsRegistered = true };
            Assert.AreEqual(UninstallerType.Unknown, UninstallerTypeAdder.GetUninstallerType(app.UninstallString));
            new InfoAdderManager(false).AddMissingInformation(app);
            Assert.AreEqual(UninstallerType.Unknown, app.UninstallerKind);
            Assert.IsFalse(app.QuietUninstallPossible);
            new InfoAdderManager(true).AddMissingInformation(app);
            Assert.AreEqual(UninstallerType.Nsis, app.UninstallerKind);
            Assert.AreEqual($"\"{path}\" /S", app.QuietUninstallString);
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void DetectorReadsOnlyTheStubAndRequiresAnUninstallerHeader()
    {
        using var data = new MemoryStream(2 * 1024 * 1024);
        data.SetLength(data.Capacity);
        var bytes = data.GetBuffer();
        "MZ"u8.CopyTo(bytes);
        "Nullsoft"u8.CopyTo(bytes.AsSpan(50));
        Assert.IsFalse(UninstallerTypeAdder.HasNsisUninstallerHeader(data));
        Assert.AreEqual(1024L * 1024, data.Position);

        const int offset = 16384;
        var header = bytes.AsSpan(offset, 28);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 0xdeadbeef);
        "NullsoftInst"u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], 256);
        data.Position = 0;
        Assert.IsFalse(UninstallerTypeAdder.HasNsisUninstallerHeader(data), "A setup must never become an uninstaller.");
        header[0] = 1;
        data.Position = 0;
        Assert.IsTrue(UninstallerTypeAdder.HasNsisUninstallerHeader(data));
        Assert.AreEqual(32768L, data.Position);
        data.SetLength(offset + 28);
        data.Position = 0;
        Assert.IsFalse(UninstallerTypeAdder.HasNsisUninstallerHeader(data));
    }

    [TestMethod]
    [DataRow("steam 42")]
    [DataRow("unrelated 42")]
    [DataRow("Steam App 2147483648")]
    [DataRow("Steam App 42 43")]
    [DataRow("Steam App 0")]
    public void MalformedSteamIdentifiersCannotSelectAnyUninstaller(string id)
    {
        var app = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Steam,
            RatingId = id,
            UninstallString = "original",
            QuietUninstallString = "original /S"
        };
        new GenerateSteamHelperStrings().AddMissingInformation(app);
        Assert.IsFalse(app.UninstallPossible);
        Assert.IsFalse(app.QuietUninstallPossible);
    }

    [TestMethod]
    public void SteamNeverGetsAnAutomatedConfirmation()
    {
        foreach (var enabled in new[] { false, true })
        {
            var app = new ApplicationUninstallerEntry
                { UninstallerKind = UninstallerType.Steam, RatingId = "Steam App 42", UninstallString = "original" };
            var rules = InfoAdderManager.CreateDefaultInfoAdders(enabled).ToArray();
            rules.OfType<GenerateSteamHelperStrings>().Single().AddMissingInformation(app);
            rules.OfType<InstallerQuietCommand>().Single().AddMissingInformation(app);
            StringAssert.Contains(app.UninstallString, " uninstall 42", StringComparison.Ordinal);
            Assert.IsFalse(app.QuietUninstallPossible);
        }
    }
}
