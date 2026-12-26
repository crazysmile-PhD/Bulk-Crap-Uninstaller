#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

internal sealed record FileRegistration(string Key, string File, string? Value, string? Client) : IJunkSource
{
    public string CategoryName => Value == null ? Localisation.Junk_Clsid_GroupName : Localisation.Junk_Registry_GroupName;

    internal bool Describes(RegistryKeyJunk item) =>
        string.Equals(item.FullRegKeyPath, Key, StringComparison.OrdinalIgnoreCase) &&
        (Value == null ? item is not RegistryValueJunk : item is RegistryValueJunk value && value.ValueName == Value) &&
        PathTools.IsFilesystemPathInsideBasePath(item.Application?.ConfirmedInstallLocation, File, false);

    internal bool OrphanedServer(RegistryKeyJunk item)
    {
        if (Value != null || !Describes(item) || !WindowsCommands.IsDrivePath(File) ||
            !string.Equals(Path.GetFullPath(File), File, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            if (!OwnedRegistry.NoLinks(Key) || FileSystemGuard.HasLink(File)) return false;
            using var key = item.OpenRegKey();
            if (key == null || ReadServer(key) != this ||
                key.GetValue("ThreadingModel") is not (null or "Both" or "Apartment" or "Free" or "Neutral")) return false;
            try { _ = System.IO.File.GetAttributes(File); }
            catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException) { return true; }
        }
        catch (Exception error) when (ExternalFailure.Path(error) || error is InvalidDataException) { return false; }
        return false;
    }

    internal void Verify(RegistryKeyJunk item)
    {
        using var key = item.OpenRegKey();
        var current = key == null ? null : Value == null ? ReadServer(key) : ReadClient(key, Value);
        if (!Describes(item) || current != this)
            throw new IOException($"Application registration changed: {Key}");
    }

    internal static FileRegistration? ReadServer(RegistryKey key)
    {
        var command = key.GetStringSafe(null);
        if (!ProcessStartCommand.TryParse(command, out var program) || !Path.IsPathFullyQualified(program.FileName))
            return null;

        var local = key.Name.EndsWith(@"\LocalServer32", StringComparison.OrdinalIgnoreCase);
        if (local)
        {
            if (!program.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                (program.Arguments.Length != 0 && !program.Arguments.Equals("-Embedding", StringComparison.OrdinalIgnoreCase)))
                return null;
        }
        else if (!key.Name.EndsWith(@"\InprocServer32", StringComparison.OrdinalIgnoreCase) ||
                 program.Arguments.Length != 0 ||
                 !(program.FileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                   program.FileName.EndsWith(".ocx", StringComparison.OrdinalIgnoreCase))) return null;

        if (key.SubKeyCount != 0 || key.GetValueNames().Any(name => name.Length != 0 &&
                (local || !name.Equals("ThreadingModel", StringComparison.OrdinalIgnoreCase)))) return null;
        return new FileRegistration(key.Name, program.FileName, null, null);
    }

    internal static FileRegistration? ReadClient(RegistryKey key, string value)
    {
        if (value.Length == 0 || key.GetStringSafe(value) is not { } path) return null;
        var parts = path.Split('\\');
        if (parts.Length != 5 || !parts[0].Equals("Software", StringComparison.OrdinalIgnoreCase) ||
            !parts[1].Equals("Clients", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(parts[2]) || string.IsNullOrWhiteSpace(parts[3]) ||
            !parts[4].Equals("Capabilities", StringComparison.OrdinalIgnoreCase)) return null;

        var software = RegistryKeyJunk.ParentOf(key.Name);
        using var open = RegistryTools.OpenRegistryKey($@"{software}\Clients\{parts[2]}\{parts[3]}\shell\open\command");
        if (open == null || open.GetValue("DelegateExecute") != null ||
            !ProcessStartCommand.TryParse(open.GetStringSafe(null), out var command) ||
            !Path.IsPathFullyQualified(command.FileName) ||
            !command.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        return new FileRegistration(key.Name, command.FileName, value, path);
    }
}

internal sealed class FileRegistrationScanner(params string[] roots) : IReportingJunkCreator
{
    private readonly TargetFileIndex<FileRegistration> _records = new();
    internal bool SkipInaccessibleRecords { get; init; }

    public string CategoryName => Localisation.Junk_Registry_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) =>
        Setup(allUninstallers, error => throw error, _ => { });

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers, Action<Exception> reportError,
        Action<string> reportProgress)
    {
        _records.Clear();
        foreach (var root in roots)
        {
            Scan(root + @"\Classes\CLSID", false);
            Scan(root + @"\Classes\WOW6432Node\CLSID", false);
            Scan(root + @"\RegisteredApplications", true);
        }

        void Add(FileRegistration? registration)
        {
            if (registration != null) _records.Add(registration.File, registration);
        }

        void Scan(string path, bool clients)
        {
            try
            {
                using var key = RegistryTools.OpenRegistryKey(path);
                if (key == null) return;
                foreach (var name in clients ? key.GetValueNames() : key.GetSubKeyNames())
                {
                    reportProgress(name);
                    try
                    {
                        if (clients)
                        {
                            Add(FileRegistration.ReadClient(key, name));
                        }
                        else if (Guid.TryParseExact(name, "B", out var id) && id != Guid.Empty)
                        {
                            AddServer(key, name + @"\InprocServer32");
                            AddServer(key, name + @"\LocalServer32");
                        }
                    }
                    catch (Exception error) when (SkipInaccessibleRecords && error is UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        System.Diagnostics.Trace.WriteLine(error);
                    }
                    catch (Exception error) when (ExternalFailure.Path(error) || error is InvalidDataException) { reportError(error); }
                }
            }
            catch (Exception error) when (ExternalFailure.Path(error)) { reportError(error); }
        }

        void AddServer(RegistryKey parent, string path)
        {
            using var server = parent.OpenSubKey(path);
            if (server != null) Add(FileRegistration.ReadServer(server));
        }
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.IsProtected || target.Package != null) yield break;
        foreach (var record in _records.Below(target.ConfirmedInstallLocation))
        {
            RegistryKeyJunk item = record.Value == null
                ? new RegistryKeyJunk(record.Key, target, record)
                : new RegistryValueJunk(record.Key, record.Value, target, record);
            item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            yield return item;
        }
    }
}
