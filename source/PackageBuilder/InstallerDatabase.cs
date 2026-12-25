using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Bcu.Packaging;

// Used only by the build and the disposable integration fixture. The shipped
// WindowsInstaller library never opens or writes a package database.
internal sealed partial class InstallerDatabase : IDisposable
{
    private uint _database;

    internal InstallerDatabase(string path)
    {
        const int create = 3;
        Check(MsiOpenDatabaseW(path, create, out _database));
    }

    internal void Initialize(string name, string publisher, string version, Guid product, Architecture architecture, bool compressed)
    {
        var platform = architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "Arm64",
            _ => throw new PlatformNotSupportedException()
        };
        Check(MsiGetSummaryInformationW(_database, 0, 7, out var summary));
        try
        {
            SetText(summary, 2, "Installation Database");
            SetText(summary, 3, name);
            SetText(summary, 4, publisher);
            SetText(summary, 7, platform + ";1033");
            SetText(summary, 9, Id(Guid.NewGuid()));
            Check(MsiSummaryInfoSetPropertyW(summary, 14, 3, 500, 0, null));
            Check(MsiSummaryInfoSetPropertyW(summary, 15, 3, compressed ? 2 : 0, 0, null));
            Check(MsiSummaryInfoPersist(summary));
        }
        finally { _ = MsiCloseHandle(summary); }

        Schema("""
            CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL PRIMARY KEY `Property`)
            CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL PRIMARY KEY `Directory`)
            CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64), `Description` CHAR(255), `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)
            CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)
            CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`,`Component_`)
            CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)
            CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64), `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)
            CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255), `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)
            CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)
            """);
        Property("ProductCode", Id(product));
        Property("ProductName", name);
        Property("ProductVersion", version);
        Property("ProductLanguage", "1033");
        Property("Manufacturer", publisher);
        Directory("TARGETDIR", null, "SourceDir");
        Add("Feature", "Feature,Level,Attributes", "Main", 1, 0);
        Action("CostInitialize", 800);
        Action("FileCost", 900);
        Action("CostFinalize", 1000);
        Action("InstallValidate", 1400);
        Action("InstallInitialize", 1500);
        Action("ProcessComponents", 1600);
        Action("UnpublishFeatures", 1800);
        Action("RemoveShortcuts", 3200);
        Action("RemoveFiles", 3500);
        Action("InstallFiles", 4000);
        Action("CreateShortcuts", 4500);
        Action("RegisterProduct", 6100);
        Action("PublishFeatures", 6300);
        Action("PublishProduct", 6400);
        Action("InstallFinalize", 6600);
    }

    internal void Directory(string id, string? parent, string name) =>
        Add("Directory", "Directory,Directory_Parent,DefaultDir", id, parent, name);

    internal void Property(string name, string value) => Add("Property", "Property,Value", name, value);

    internal void Action(string name, int sequence, string? condition = null) =>
        Add("InstallExecuteSequence", "Action,Condition,Sequence", name, condition, sequence);

    internal void File(string key, string directory, Guid component, string name, int size, int sequence,
        bool compressed, string? version = null)
    {
        const int sixtyFourBit = 256;
        Add("Component", "Component,ComponentId,Directory_,Attributes,KeyPath", key, Id(component), directory, sixtyFourBit, key);
        Add("FeatureComponents", "Feature_,Component_", "Main", key);
        Add("File", "File,Component_,FileName,FileSize,Version,Attributes,Sequence",
            key, key, name, size, version, compressed ? 16384 : 8192, sequence);
    }

    internal void Schema(string sql)
    {
        foreach (var statement in sql.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            Execute(statement, 0);
    }

    internal readonly record struct Binary(string Path);

    // Only schema identifiers enter SQL. Property values, paths and streams use bound parameters.
    internal void Add(string table, string columns, params ReadOnlySpan<object?> fields)
    {
        var record = MsiCreateRecord(fields.Length);
        if (record == 0) throw new InvalidOperationException("Could not allocate a Windows Installer record.");
        try
        {
            for (var i = 0; i < fields.Length; i++)
            {
                Check(fields[i] switch
                {
                    null => 0,
                    string text => MsiRecordSetStringW(record, i + 1, text),
                    int number => MsiRecordSetInteger(record, i + 1, number),
                    Binary file => MsiRecordSetStreamW(record, i + 1, file.Path),
                    _ => throw new ArgumentException("Invalid Windows Installer field.", nameof(fields))
                }, table);
            }
            var names = columns.Replace(",", "`,`", StringComparison.Ordinal);
            var parameters = string.Join(',', System.Linq.Enumerable.Repeat("?", fields.Length));
            Execute($"INSERT INTO `{table}` (`{names}`) VALUES ({parameters})", record);
        }
        finally { _ = MsiCloseHandle(record); }
    }

    private void Execute(string statement, uint record)
    {
        Check(MsiDatabaseOpenViewW(_database, statement, out var view), statement);
        try { Check(MsiViewExecute(view, record), statement); }
        finally { _ = MsiCloseHandle(view); }
    }

    internal void Commit() => Check(MsiDatabaseCommit(_database));

    public void Dispose()
    {
        if (_database == 0) return;
        _ = MsiCloseHandle(_database);
        _database = 0;
    }

    private static string Id(Guid guid) => guid.ToString("B").ToUpperInvariant();

    private static void SetText(uint summary, int field, string value) =>
        Check(MsiSummaryInfoSetPropertyW(summary, field, 30, 0, 0, value));

    private static void Check(int result, string context = "Creating the MSI database")
    {
        if (result != 0) throw new Win32Exception(result, $"{context} failed with MSI code {result}.");
    }

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiOpenDatabaseW(string path, nint mode, out uint database);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiDatabaseOpenViewW(uint database, string query, out uint view);

    [LibraryImport("msi.dll")]
    private static partial int MsiViewExecute(uint view, uint record);

    [LibraryImport("msi.dll")]
    private static partial int MsiCloseHandle(uint handle);

    [LibraryImport("msi.dll")]
    private static partial int MsiGetSummaryInformationW(uint database, nint path, int updates, out uint summary);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiSummaryInfoSetPropertyW(uint summary, int field, int type, int number, nint time, string? value);

    [LibraryImport("msi.dll")]
    private static partial int MsiSummaryInfoPersist(uint summary);

    [LibraryImport("msi.dll")]
    private static partial int MsiDatabaseCommit(uint database);

    [LibraryImport("msi.dll")]
    private static partial uint MsiCreateRecord(int fields);

    [LibraryImport("msi.dll")]
    private static partial int MsiRecordSetInteger(uint record, int index, int value);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiRecordSetStringW(uint record, int index, string value);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiRecordSetStreamW(uint record, int index, string path);
}
