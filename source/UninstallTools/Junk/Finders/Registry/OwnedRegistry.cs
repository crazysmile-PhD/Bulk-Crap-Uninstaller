#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

// Probe only keys derived from the registered product and its executables. Neither a
// matching name nor a single value pointing at the app authorizes deleting a tree.
internal sealed class OwnedRegistry(IReadOnlyCollection<ApplicationUninstallerEntry> batch) : IJunkCreator
{
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private const string AppPaths = @"\Microsoft\Windows\CurrentVersion\App Paths\";
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "file", "http", "https", "ftp", "ftps", "mailto", "tel", "sms", "news", "shell", "folder", "directory",
        "drive", "unknown", "applications", "exefile", "comfile", "batfile", "cmdfile", "lnkfile", "txtfile",
        "htmlfile", "clsid", "interface", "typelib", "appid", "installer", "policies", "explorer", "system",
        "protocols", "commandstore", "setup", "uninstall", "update", "cmd", "rundll32", "msiexec", "powershell",
        "common", "programs", "permissions", "security", "services", "shared", "drivers", "environment", "default"
    };
    private readonly Dictionary<RegistryKeyJunk, Func<bool>> _proofs = new(ReferenceEqualityComparer.Instance);
    private CleanupOwnership? _owners;
    public string CategoryName => Localisation.Junk_Registry_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
    {
        _proofs.Clear();
        _owners = new CleanupOwnership(allUninstallers.Concat(batch).Distinct());
    }

    private bool Exclusive(ApplicationUninstallerEntry app, string directory) =>
        RemovalPolicy.CanSuggestByName(app) && FolderRemoval.IsCandidate(directory) && !RecoveryData.IsProtectedPath(directory) &&
        !FileSystemGuard.HasLink(directory) && _owners?.HasExclusiveFolder(app, directory) == true;

    internal static bool Matches(RegistryKeyJunk item)
    {
        if (item.Source is not OwnedRegistry source || !source._proofs.TryGetValue(item, out var check)) return false;
        try { return check(); }
        catch (Exception error) when (ExternalFailure.Path(error) || error is InvalidDataException) { return false; }
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if ((target.CapturedRegistryRoot ?? target.ConfirmedInstallLocation) is not { } directory ||
            !Exclusive(target, directory)) return [];

        var names = TargetedReferences.ProductNames(target, directory);
        names.RemoveWhere(name => !Safe(name));
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in (target.SortedExecutables ?? []).Append(target.CapturedRegistryExecutable ?? target.DisplayIcon))
            if (file != null && file.EndsWith(".exe", IgnoreCase) && !file.Equals(target.UninstallerFullFilename, IgnoreCase) &&
                Safe(Path.GetFileNameWithoutExtension(file)) && RemovalLocations.Default.Allows(file, false) &&
                PathTools.IsFilesystemPathInsideBasePath(directory, file, false))
                files.Add(file);

        var classes = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (var file in files) classes.Add(Path.GetFileNameWithoutExtension(file));
        var result = new List<IJunkResult>();
        foreach (var root in SoftwareRegKeyScanner.DefaultRoots())
        {
            foreach (var name in names)
            {
                Probe(root + "\\" + name, key => Product(key, target, directory));
                if (target.Publisher is { } publisher && Safe(publisher))
                    Probe(root + "\\" + publisher + "\\" + name, key => Product(key, target, directory));
            }
            if (root is not (SoftwareRegKeyScanner.KeyCu or SoftwareRegKeyScanner.KeyLm)) continue;
            foreach (var file in files)
                Probe(root + AppPaths + Path.GetFileName(file), key => AppPath(key, file, directory));
            foreach (var name in classes)
                if (char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+'))
                    Probe(root + @"\Classes\" + name, key => Class(key, files));
        }
        return result;

        void Probe(string path, Func<RegistryKey, bool> verify)
        {
            var item = new RegistryKeyJunk(path, target, this);
            bool Check()
            {
                using var key = item.OpenRegKey();
                return key != null && NoLinks(path) && verify(key) &&
                       string.Equals(target.CapturedRegistryRoot ?? target.ConfirmedInstallLocation, directory, IgnoreCase) &&
                       Exclusive(target, directory);
            }
            _proofs.Add(item, Check);
            if (!Matches(item))
            {
                _proofs.Remove(item);
                return;
            }
            item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            result.Add(item);
        }
    }

    internal static bool Safe(string name) => name.Length >= 3 && TargetedReferences.SafeName(name) &&
        !Reserved.Contains(name) && !name.StartsWith("ms-", IgnoreCase) && !name.StartsWith("windows.", IgnoreCase);

    private static string? Read(RegistryKey key, string name) =>
        key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string { Length: <= 2048 } &&
        key.GetValueKind(name) == RegistryValueKind.String ? key.GetStringSafe(name) : null;

    private static bool Product(RegistryKey key, ApplicationUninstallerEntry app, string directory)
    {
        if (key.SubKeyCount != 0 || key.ValueCount > 8) return false;
        var linked = false;
        foreach (var name in key.GetValueNames())
        {
            if (Read(key, name) is not { Length: > 0 } value) return false;
            switch (name.ToUpperInvariant())
            {
                case "INSTALLDIR" or "INSTALLPATH" or "INSTALLLOCATION" or "PATH":
                    if (!Path.TrimEndingDirectorySeparator(value).Equals(directory, IgnoreCase)) return false;
                    linked = true;
                    break;
                case "PUBLISHER" when value.Equals(app.Publisher, IgnoreCase):
                case "DISPLAYNAME" when value.Equals(app.DisplayName, IgnoreCase):
                case "VERSION" or "DISPLAYVERSION" when value.Equals(app.DisplayVersion, IgnoreCase):
                    break;
                default: return false;
            }
        }
        return linked;
    }

    private static bool AppPath(RegistryKey key, string file, string directory) =>
        key.SubKeyCount == 0 && key.ValueCount is 1 or 2 && Read(key, "") is { } command &&
        (file.Equals(command, IgnoreCase) || command.Equals($"\"{file}\"", IgnoreCase)) &&
        (key.ValueCount == 1 || Read(key, "Path") is { } path &&
            Path.TrimEndingDirectorySeparator(path).Equals(directory, IgnoreCase)) && Missing(file);

    internal static bool Missing(string file)
    {
        if (FileSystemGuard.HasLink(file)) return false;
        try { _ = File.GetAttributes(file); return false; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return true; }
    }

    private static bool Class(RegistryKey key, HashSet<string> files)
    {
        if (key.SubKeyCount is not (1 or 2) || key.ValueCount > 2) return false;
        foreach (var name in key.GetValueNames())
        {
            if (name.Length == 0 && Read(key, name) is { Length: <= 160 } title &&
                !title.AsSpan().ContainsAny('\r', '\n', '\\') && (title.Length == 0 ||
                    title.StartsWith("URL:", IgnoreCase) || title.Equals(key.GetKeyName(), IgnoreCase))) continue;
            if (!name.Equals("URL Protocol", IgnoreCase) || Read(key, name) is not { Length: 0 }) return false;
        }
        using var shell = key.OpenSubKey("shell");
        using var open = shell?.OpenSubKey("open");
        using var command = open?.OpenSubKey("command");
        if (shell is not { ValueCount: 0, SubKeyCount: 1 } || open is not { ValueCount: 0, SubKeyCount: 1 } ||
            command is not { ValueCount: 1, SubKeyCount: 0 } || !NoLinks(command.Name) ||
            !ProcessStartCommand.TryParse(Read(command, ""), out var program) ||
            program.Arguments is not ("\"%1\"" or "%1" or "\"%L\"" or "-- \"%1\"" or "--open-url -- \"%1\"") ||
            !files.Contains(program.FileName) || !Missing(program.FileName)) return false;
        if (key.SubKeyCount == 1) return true;
        using var icon = key.OpenSubKey("DefaultIcon");
        if (icon is not { ValueCount: 1, SubKeyCount: 0 } || !NoLinks(icon.Name) || Read(icon, "") is not { } raw) return false;
        if (raw.EndsWith(",0", StringComparison.Ordinal)) raw = raw[..^2];
        return raw.Equals(program.FileName, IgnoreCase) || raw.Equals($"\"{program.FileName}\"", IgnoreCase);
    }

    // Opening a key normally can silently follow a registry symbolic link. Inspect
    // each component with REG_OPTION_OPEN_LINK before trusting the resolved branch.
    internal static bool NoLinks(string path)
    {
        var root = RegistryTools.GetKeyRoot(path, true);
        if (root is not ("HKCU" or "HKLM")) return false;
        using var hive = RegistryKey.OpenBaseKey(root == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine,
            RegistryView.Default);
        var current = string.Empty;
        foreach (var component in RegistryTools.StripKeyRoot(path).Split('\\'))
        {
            current = current.Length == 0 ? component : current + "\\" + component;
            var result = RegOpenKeyExW(hive.Handle, current, 8, 1, out var handle);
            using (handle)
            {
                if (result != 0) return false;
                var data = new byte[512];
                var length = data.Length;
                var status = RegQueryValueExW(handle, "SymbolicLinkValue", IntPtr.Zero, out var type, data, ref length);
                if (status == 2) continue;
                // Windows mounts HKCU\Software\Classes via its own per-user registry link.
                // Only the exact current user's Classes hive is an acceptable destination.
                if (status != 0 || type != 6 || root != "HKCU" || !current.Equals(@"Software\Classes", IgnoreCase) ||
                    length <= 0 || length > data.Length || length % 2 != 0) return false;
                using var identity = WindowsIdentity.GetCurrent();
                if (identity.User is not { } sid ||
                    !Encoding.Unicode.GetString(data, 0, length).TrimEnd('\0').Equals(
                        $@"\Registry\User\{sid.Value}_Classes", IgnoreCase)) return false;
            }
        }
        return true;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyExW(SafeRegistryHandle key, string subKey, int options, int access,
        out SafeRegistryHandle result);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(SafeRegistryHandle key, string value, IntPtr reserved,
        out int type, [Out] byte[] data, ref int size);
}
