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

// Keep the physical registry view, the exact leaf/value and the file it points to
// together. A matching CLSID, ProgID, extension or product name is never sufficient.
internal sealed record FileRegistration(string Key, string File, string? Value, string? Client) : IJunkSource
{
    public string CategoryName => Value == null ? Localisation.Junk_Clsid_GroupName : Localisation.Junk_Registry_GroupName;

    internal bool Describes(RegistryKeyJunk item) =>
        string.Equals(item.FullRegKeyPath, Key, StringComparison.OrdinalIgnoreCase) &&
        (Value == null ? item is not RegistryValueJunk : item is RegistryValueJunk value && value.ValueName == Value) &&
        PathTools.IsFilesystemPathInsideBasePath(item.Application?.InstallLocation, File, false);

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

        // Keep MSI advertisements, versioned servers, alternate executables and other
        // compound registrations intact. The only optional value we understand is ThreadingModel.
        if (key.SubKeyCount != 0 || key.GetValueNames().Any(name => name.Length != 0 &&
                (local || !name.Equals("ThreadingModel", StringComparison.OrdinalIgnoreCase)))) return null;
        return new FileRegistration(key.Name, program.FileName, null, null);
    }

    internal static FileRegistration? ReadClient(RegistryKey key, string value)
    {
        // Only conventional desktop client registrations expose a matching open command.
        // Never follow a value to a package, another hive or an arbitrary owner subtree.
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
    private readonly List<(string File, FileRegistration Registration)> _records = [];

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

        // Normalize once per scan and group descendants together. Matching another
        // application then costs a binary search plus a walk over its own records.
        _records.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.File, b.File));

        void Add(FileRegistration? registration)
        {
            if (registration != null && PathTools.NormalizeFilesystemPathForComparison(registration.File) is { } file)
                _records.Add((file, registration));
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
        var directory = PathTools.NormalizeFilesystemPathForComparison(target.InstallLocation);
        if (directory == null || target.IsProtected || target.Package != null) yield break;
        var prefix = directory + "/";
        int low = 0, high = _records.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (StringComparer.OrdinalIgnoreCase.Compare(_records[middle].File, prefix) < 0) low = middle + 1;
            else high = middle;
        }
        for (var index = low; index < _records.Count; index++)
        {
            var (file, record) = _records[index];
            if (!file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) yield break;
            RegistryKeyJunk item = record.Value == null
                ? new RegistryKeyJunk(record.Key, target, record)
                : new RegistryValueJunk(record.Key, record.Value, target, record);
            item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            yield return item;
        }
    }
}
