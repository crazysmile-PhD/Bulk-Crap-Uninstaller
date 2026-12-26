using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class FirefoxCacheTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-browser-");
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _app = new()
    {
        DisplayName = "Firefox Developer Edition (x64 en-US)", Publisher = "Mozilla", IsRegistered = true
    };
    private readonly ApplicationUninstallerEntry _other = new() { DisplayName = "Other Browser" };
    private string Local => Path.Combine(_root.FullName, "Local");
    private string Roaming => Path.Combine(_root.FullName, "Roaming");
    private string Install => Path.Combine(_root.FullName, "Install");
    private string Config => Path.Combine(Roaming, @"Mozilla\Firefox\Profiles\a.dev-edition-default\compatibility.ini");

    [TestInitialize]
    public void Init()
    {
        _app.RegistryPath = _registration.FullName;
        _app.InstallLocation = Install;
        _app.UninstallerFullFilename = Path.Combine(Install, @"uninstall\helper.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
        File.WriteAllLines(Config, ["[Compatibility]", $"LastPlatformDir={Install}", $@"LastAppDir={Install}\browser"]);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private string MakeEntry(uint version = 4, uint flags = 0)
    {
        ReadOnlySpan<byte> key = ":https://example.invalid/asset"u8;
        var folder = Directory.CreateDirectory(Path.Combine(Local, @"Mozilla\Firefox\Profiles\a.dev-edition-default\cache2\entries"));
#pragma warning disable CA5350
        var path = Path.Combine(folder.FullName, Convert.ToHexString(SHA1.HashData(key)));
#pragma warning restore CA5350
        const int size = 270000;
        var data = new byte[size + 8 + 32 + key.Length + 1 + 8];
        var header = data.AsSpan(size + 8);
        BinaryPrimitives.WriteUInt32BigEndian(header, version);
        BinaryPrimitives.WriteInt32BigEndian(header[24..], key.Length);
        BinaryPrimitives.WriteUInt32BigEndian(header[28..], flags);
        key.CopyTo(header[32..]);
        BinaryPrimitives.WriteUInt32BigEndian(header[^8..], version);
        BinaryPrimitives.WriteInt32BigEndian(header[^4..], size);
        File.WriteAllBytes(path, data);
        return path;
    }

    private CleanupReview Scan(InventorySnapshot inventory) => new(inventory,
        report => JunkManager.ScanWith([_app], [_other], _ => { },
            [new ApplicationDataHints([_app], [Local, Roaming]) { LocalRoot = Local, RoamingRoot = Roaming }],
            report), afterUninstall: true);

    [TestMethod]
    public void ProfileMustStillBelongToTheUninstalledCopy()
    {
        var path = MakeEntry();
        var inventory = new InventorySnapshot([_other], true);
        var review = Scan(inventory);
        Assert.AreEqual(path, review.AutomaticItems.Single().GetDisplayName());
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.AutomaticItems, () => { }));
        File.AppendAllLines(Config, ["LastPlatformDir=C:\\AnotherFirefox"]);
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single()));
        Assert.IsTrue(File.Exists(path));
        Assert.IsEmpty(Scan(inventory).AutomaticItems);
    }

    [TestMethod]
    public void DoNotRecyclePinnedUnknownOrRenamedFiles()
    {
        var inventory = new InventorySnapshot([_other], true);
        foreach (var flags in new uint[] { 1, 2, 3 })
            Assert.IsFalse(FirefoxCache.IsEntry(MakeEntry(flags: flags)));
        Assert.IsFalse(FirefoxCache.IsEntry(MakeEntry(version: 5)));
        var path = MakeEntry();
        File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, new string('0', 40)));
        File.WriteAllText(path, "a note");
        Assert.IsEmpty(Scan(inventory).AutomaticItems);
    }

    [TestMethod]
    public void StartupCachesRequireTheExpectedSignatureAndValidHeaderLength()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Local, @"Mozilla\Firefox\Profiles\a.dev-edition-default\startupCache"));
        var path = Path.Combine(dir.FullName, "scriptCache-child-current.bin");
        var bytes = new byte[64];
        "mozXDRcachev003\0"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 8);
        File.WriteAllBytes(path, bytes);
        File.WriteAllBytes(Path.Combine(dir.FullName, "urlCache.bin"), bytes);
        File.WriteAllText(Path.Combine(dir.FullName, "scriptCache.bin"), "personal notes");
        File.WriteAllBytes(Path.Combine(dir.FullName, "saved.bin"), bytes);
        var inventory = new InventorySnapshot([_other], true);
        Assert.AreEqual(path, Scan(inventory).AutomaticItems.Single().GetDisplayName());
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), uint.MaxValue);
        File.WriteAllBytes(path, bytes);
        Assert.IsEmpty(Scan(inventory).AutomaticItems);
    }

    [TestMethod]
    public void ASecondInstallationOrUnexpectedPublisherBlocksRemoval()
    {
        MakeEntry();
        var inventory = new InventorySnapshot([_other], true);
        _other.InstallLocation = Install;
        _other.Publisher = _app.Publisher;
        _other.DisplayName = _app.DisplayName;
        _other.UninstallerFullFilename = _app.UninstallerFullFilename;
        Assert.IsEmpty(Scan(inventory).AutomaticItems);
        _other.UninstallerFullFilename = null;
        _app.Publisher = "Other";
        Assert.IsEmpty(Scan(inventory).AutomaticItems);
    }
}
