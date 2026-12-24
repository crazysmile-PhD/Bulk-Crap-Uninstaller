/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Factory.InfoAdders;

internal sealed class WebBrowserMarker : IMissingInfoAdder
{
    internal static FrozenSet<string> Executables { get; } = ReadBrowsers();

    private static FrozenSet<string> ReadBrowsers()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReadClients(Registry.CurrentUser, @"SOFTWARE\Clients\StartMenuInternet", paths);
        ReadClients(Registry.LocalMachine, @"SOFTWARE\Clients\StartMenuInternet", paths);
        ReadClients(Registry.LocalMachine, @"SOFTWARE\Wow6432Node\Clients\StartMenuInternet", paths);
        return paths.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    private static void ReadClients(RegistryKey hive, string root, HashSet<string> paths)
    {
        try
        {
            using var clients = hive.OpenSubKey(root);
            if (clients == null) return;
            foreach (var name in clients.GetSubKeyNames())
            {
                try
                {
                    using var key = clients.OpenSubKey(name + @"\shell\open\command");
                    if (TryGetExecutable(key?.GetStringSafe(null)) is { } path) paths.Add(path);
                }
                catch (Exception ex) when (ExternalFailure.Path(ex) || ex is InvalidDataException) { Trace.WriteLine(ex); }
            }
        }
        catch (Exception ex) when (ExternalFailure.Path(ex)) { Trace.WriteLine(ex); }
    }

    internal static string? TryGetExecutable(string? value) =>
        ProcessStartCommand.TryParse(value, out var command) && Path.IsPathFullyQualified(command.FileName) &&
        command.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? command.FileName : null;

    public void AddMissingInformation(ApplicationUninstallerEntry target)
    {
        if (target.SortedExecutables == null) return;
        foreach (var file in target.SortedExecutables)
        {
            if (!Executables.Contains(file)) continue;
            target.IsWebBrowser = true;
            break;
        }
    }

    public InfoAdderPriority Priority => InfoAdderPriority.RunLast;
    public bool CanRun(ApplicationUninstallerEntry entry) => !entry.IsWebBrowser && entry.SortedExecutables is { Length: > 0 };
}
