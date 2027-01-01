using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Properties;
using static System.Environment;

namespace UninstallTools.Junk.Finders;

internal sealed class TargetedReferences : IJunkCreator
{
    private readonly string[] _software;
    private readonly string[] _menus;
    private readonly string[] _desktops;
    private CleanupOwnership? _owners;

    internal TargetedReferences() : this(SoftwareRegKeyScanner.DefaultRoots().ToArray(),
        [GetFolderPath(SpecialFolder.Programs), GetFolderPath(SpecialFolder.CommonPrograms)],
        [GetFolderPath(SpecialFolder.DesktopDirectory), GetFolderPath(SpecialFolder.CommonDesktopDirectory)]) { }

    internal TargetedReferences(string[] software, string[] menus, string[] desktops)
    {
        _software = software;
        _menus = menus;
        _desktops = desktops;
    }

    public string CategoryName => Localisation.Junk_Registry_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) => _owners = new CleanupOwnership(allUninstallers);

    internal void CaptureInstallerLinks(ApplicationUninstallerEntry target)
    {
        target.InstallerLinks = null;
        var product = ShortcutTarget.RegisteredProduct(target);
        if (target.IsProtected || product == Guid.Empty) return;
        foreach (var path in LinkPaths(target, ProductNames(target, target.ConfirmedInstallLocation)))
        {
            try
            {
                if (ShortcutTarget.Capture(path, product) is not { } link) continue;
                target.InstallerLinks ??= new(StringComparer.OrdinalIgnoreCase);
                target.InstallerLinks[path] = link;
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex)) { Trace.WriteLine(ex.GetType().Name); }
        }
    }

    private IEnumerable<string> LinkPaths(ApplicationUninstallerEntry target, HashSet<string> names) =>
        ShortcutPaths(_menus, _desktops, names, SafeName(target.Publisher) ? target.Publisher : null);

    // Short executable names can identify a product for review. Never expand
    // automatic cache rules or infer a brand from an arbitrary three-letter prefix.
    internal static string? ShortProductName(ApplicationUninstallerEntry target) =>
        target.CapturedRegistryExecutable is { } exe &&
        Path.GetFileNameWithoutExtension(exe) is { Length: 3 } stem && SafeName(stem) &&
        target.DisplayName.StartsWith(stem + " ", StringComparison.OrdinalIgnoreCase) ? stem : null;

    internal static HashSet<string> ProductNames(ApplicationUninstallerEntry target, string? directory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (SafeName(target.DisplayName)) names.Add(target.DisplayName);
        if (SafeName(target.DisplayNameTrimmed)) names.Add(target.DisplayNameTrimmed);
        if (!string.IsNullOrEmpty(directory))
        {
            var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
            if (SafeName(folder)) names.Add(folder);
        }
        return names;
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if (target.IsProtected || target.Package != null ||
            target.UninstallerKind is UninstallerType.WindowsFeature or UninstallerType.StoreApp) yield break;

        var directory = target.ConfirmedInstallLocation;
        var exclusive = FolderRemoval.IsCandidate(directory) && _owners?.HasExclusiveFolder(target) == true &&
                        !FileSystemGuard.HasLink(directory);
        if (target.InstallerLinks != null)
        {
            foreach (var link in target.InstallerLinks.Values)
            {
                if (!link.Unchanged) continue;
                var candidate = new FileSystemJunk(new FileInfo(link.Filename), target, link);
                if (link.Describes(candidate)) yield return Owned(candidate);
            }
        }
        if (!exclusive || directory == null) yield break;

        var names = ProductNames(target, directory);
        var publisher = SafeName(target.Publisher) ? target.Publisher : null;
        foreach (var root in _software)
        {
            using var clients = RegistryTools.OpenRegistryKey(root + @"\RegisteredApplications");
            foreach (var name in names)
            {
                if (clients != null && FileRegistration.ReadClient(clients, name) is { } client &&
                    PathTools.IsFilesystemPathInsideBasePath(directory, client.File, false))
                    yield return Owned(new RegistryValueJunk(client.Key, name, target, client));
                foreach (var path in ProductKeys(root, name, publisher))
                {
                    using var key = RegistryTools.OpenRegistryKey(path);
                    if (key != null && ReferencesOnly(key, directory))
                        yield return Owned(new RegistryKeyJunk(key.Name, target, this));
                }
            }
        }
        foreach (var path in LinkPaths(target, names))
        {
            if (target.InstallerLinks?.ContainsKey(path) == true || !File.Exists(path) || FileSystemGuard.HasLink(path)) continue;
            if (ShortcutTarget.Read(path) is not { } shortcut) continue;
            var item = new FileSystemJunk(new FileInfo(path), target, shortcut);
            if (shortcut.Describes(item)) yield return Owned(item);
        }

        static IJunkResult Owned(IJunkResult item)
        {
            item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            return item;
        }
    }

    private static IEnumerable<string> ProductKeys(string root, string name, string? publisher)
    {
        yield return root + "\\" + name;
        if (publisher != null) yield return root + "\\" + publisher + "\\" + name;
    }

    internal static bool ReferencesOnly(RegistryKey key, string directory)
    {
        var root = PathTools.NormalizeFilesystemPathForComparison(directory);
        if (root == null) return false;
        var direct = false;
        foreach (var location in SoftwareRegKeyScanner.ReadLocations(key))
        {
            if (!string.Equals(location.Path, root, StringComparison.OrdinalIgnoreCase)) return false;
            if (!location.Command) direct = true;
        }
        if (!direct) return false;

        var conflict = false;
        RegistryTree.Visit(key, child =>
        {
            if (child != key && SoftwareRegKeyScanner.ReadLocations(child)
                    .Any(location => !location.Within(root)))
                conflict = true;
        });
        return !conflict;
    }

    internal static bool SafeName([NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= 128 } && value[^1] is not ('.' or ' ') &&
        !char.IsWhiteSpace(value[0]) && value.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !SoftwareRegKeyScanner.IsExcluded(value);

    internal static IEnumerable<string> ShortcutPaths(string[] menus, string[] desktops,
        HashSet<string> names, string? publisher)
    {
        foreach (var desktop in desktops)
            if (WindowsCommands.IsDrivePath(desktop))
                foreach (var name in names) yield return Path.Combine(desktop, name + ".lnk");

        foreach (var menu in menus)
        {
            if (!WindowsCommands.IsDrivePath(menu)) continue;
            foreach (var name in names)
            {
                var link = name + ".lnk";
                yield return Path.Combine(menu, link);
                yield return Path.Combine(menu, name, link);
                if (publisher != null && !string.Equals(publisher, name, StringComparison.OrdinalIgnoreCase))
                    yield return Path.Combine(menu, publisher, link);
            }
        }
    }
}
