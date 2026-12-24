/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Klocman;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;
using static System.Environment;

namespace UninstallTools.Junk.Finders.Misc;

internal sealed record ShortcutTarget(string Filename, string Destination) : IJunkSource
{
    public string CategoryName => Localisation.Junk_Shortcut_GroupName;

    internal bool Describes(FileSystemJunk item)
    {
        if (item.Path is not FileInfo || item.Application is not { } owner ||
            !string.Equals(item.ReviewedPath, Filename, StringComparison.OrdinalIgnoreCase)) return false;
        if (Destination.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
            return owner.UninstallerKind == UninstallerType.Steam &&
                   SteamFactory.TryGetAppId(owner.RatingId ?? owner.RegistryKeyName, out var id) &&
                   ShortcutJunk.PointsToSteamApp(Destination, id);

        return ShortcutJunk.PointsToLocation(Destination, owner.ConfirmedInstallLocation, false);
    }

    internal void Verify(FileSystemJunk item)
    {
        if (!Describes(item) || Read(Filename) != this)
            throw new IOException($"The shortcut changed during review: {Filename}");
    }

    internal static ShortcutTarget? Read(string filename) =>
        FromCommand(filename, WindowsTools.ResolveShortcutCommand(filename));

    internal static ShortcutTarget? FromCommand(string filename, string command)
    {
        // A launcher plus arguments can select a different program, document or profile.
        if (!filename.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
            !ProcessStartCommand.TryParse(command, out var program) || program.Arguments.Length != 0)
            return null;
        var path = program.FileName;
        if (!path.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) &&
            (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !RemovalLocations.Default.Allows(path, false) ||
             PathTools.IsFilesystemPathInsideBasePath(UninstallToolsGlobalConfig.AssemblyLocation, path, true)))
            return null;
        return new ShortcutTarget(filename, path);
    }
}

public sealed class ShortcutJunk : IJunkCreator
{
    private readonly TargetFileIndex<ShortcutTarget> _links = new();
    private readonly List<ShortcutTarget> _games = [];

    public string CategoryName => Localisation.Junk_Shortcut_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
    {
        _links.Clear();
        _games.Clear();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddFolder(SpecialFolder.Programs, SpecialFolder.Startup);
        AddFolder(SpecialFolder.CommonPrograms, SpecialFolder.CommonStartup);
        AddFolder(SpecialFolder.DesktopDirectory, null);
        AddFolder(SpecialFolder.CommonDesktopDirectory, null);

        void AddFolder(SpecialFolder location, SpecialFolder? startup)
        {
            var root = GetFolderPath(location);
            if (string.IsNullOrWhiteSpace(root) || FileSystemGuard.HasLink(root)) return;
            var excluded = startup.HasValue ? GetFolderPath(startup.Value) : null;
            var options = FileSystemGuard.ScanOptions(startup.HasValue ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
            try
            {
                foreach (var filename in Directory.EnumerateFiles(root, "*.lnk", options))
                {
                    // Startup shortcuts have separate move, disable and backup semantics.
                    if (!visited.Add(filename) || PathTools.IsFilesystemPathInsideBasePath(excluded, filename, false)) continue;
                    try
                    {
                        if (ShortcutTarget.Read(filename) is { } target) Add(target);
                    }
                    catch (Exception ex) when (ExternalFailure.Deployment(ex))
                    {
                        // An unreadable link provides no evidence and must stay untouched.
                        Trace.WriteLine(ex.GetType().Name);
                    }
                }
            }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal void Add(ShortcutTarget target)
    {
        if (target.Destination.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)) _games.Add(target);
        else _links.Add(target.Destination, target);
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.IsProtected || target.Package != null) yield break;

        foreach (var link in _links.Below(target.ConfirmedInstallLocation))
            yield return Create(link, target);
        if (target.UninstallerKind == UninstallerType.Steam &&
            SteamFactory.TryGetAppId(target.RatingId ?? target.RegistryKeyName, out var appId))
            foreach (var link in _games)
                if (PointsToSteamApp(link.Destination, appId)) yield return Create(link, target);

        static FileSystemJunk Create(ShortcutTarget link, ApplicationUninstallerEntry app)
        {
            var result = new FileSystemJunk(new FileInfo(link.Filename), app, link);
            result.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            return result;
        }
    }

    internal static bool PointsToSteamApp(string link, uint appId) =>
        appId != 0 && (string.Equals(link, $"steam://rungameid/{appId}", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(link, $"steam://run/{appId}", StringComparison.OrdinalIgnoreCase));

    internal static bool PointsToLocation(string link, string? target, bool exactFile)
    {
        var path = PathTools.NormalizeFilesystemPathForComparison(target);
        if (path == null || path.Length <= 2) return false;
        var destination = PathTools.NormalizeFilesystemPathForComparison(link);
        return exactFile ? string.Equals(path, destination, StringComparison.OrdinalIgnoreCase) :
            PathTools.ContainsNormalizedPath(path, destination, false);
    }
}
