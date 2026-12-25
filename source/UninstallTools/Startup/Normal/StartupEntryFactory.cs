/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Startup.Normal;

public static class StartupEntryFactory
{
    internal static readonly IReadOnlyList<StartupPointData> RunLocations =
    [
        StartupPointData.Registry(true, wow: true),
        StartupPointData.Registry(true, once: true, wow: true),
        StartupPointData.Registry(true),
        StartupPointData.Registry(false),
        StartupPointData.Registry(true, once: true),
        StartupPointData.Registry(false, once: true),
        StartupPointData.Folder(false, Environment.GetFolderPath(Environment.SpecialFolder.Startup)),
        StartupPointData.Folder(true, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup))
    ];

    public static IEnumerable<StartupEntry> GetStartupItems(Action<Exception> reportError)
    {
        ArgumentNullException.ThrowIfNull(reportError);
        return Read(RunLocations, reportError);
    }

    // Discovery is read-only. Open the approval key once per location, even when
    // there are hundreds of values. A missing optional key is an empty collection.
    internal static List<StartupEntry> Read(IEnumerable<StartupPointData> points, Action<Exception> reportError)
    {
        var results = new List<StartupEntry>();
        foreach (var point in points)
        {
            try { ReadPoint(point); }
            catch (Exception ex) when (StartupManager.IsAccessFailure(ex)) { reportError(ex); }
        }
        return results;

        void ReadPoint(StartupPointData point)
        {
            using var approval = RegistryTools.OpenRegistryKey(point.ApprovalPath);
            if (point.IsRegKey) ReadRegistry(point, approval);
            else ReadDirectory(point, approval);
        }

        void ReadRegistry(StartupPointData point, RegistryKey? approval)
        {
            using var run = RegistryTools.OpenRegistryKey(point.Path);
            if (run == null) return;
            foreach (var name in run.GetValueNames())
            {
                if (name.Length == 0) continue;
                try
                {
                    if (run.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string { Length: > 0 } value)
                        continue;
                    results.Add(new StartupEntry(point, name, value, run.GetValueKind(name), ReadState(approval, name)));
                }
                catch (Exception ex) when (StartupManager.IsAccessFailure(ex)) { reportError(ex); }
            }
        }

        void ReadDirectory(StartupPointData point, RegistryKey? approval)
        {
            if (!Directory.Exists(point.Path) || FileSystemGuard.HasLink(point.Path)) return;
            foreach (var file in Directory.EnumerateFiles(point.Path, "*.lnk", FileSystemGuard.ScanOptions(SearchOption.TopDirectoryOnly)))
            {
                try
                {
                    var name = Path.GetFileName(file);
                    var identity = FileSystemGuard.ReadIdentity(file, false);
                    var command = WindowsTools.ResolveShortcutCommand(file);
                    if (identity == null || identity != FileSystemGuard.ReadIdentity(file, false))
                        throw new IOException($"Startup shortcut changed: {file}");
                    results.Add(new StartupEntry(point, name, command, RegistryValueKind.String, ReadState(approval, name), identity));
                }
                catch (Exception ex) when (StartupManager.IsAccessFailure(ex)) { reportError(ex); }
            }
        }
    }

    private static bool ReadState(RegistryKey? key, string name) =>
        key?.GetValue(name) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
}
