/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Klocman;
using Microsoft.Win32.Interop;

#nullable enable annotations

namespace ScriptHelper;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => HelperTools.RunCommand(() => Run(args, ListTweaks, Uninstall));

    private enum Verb { None, List, Uninstall }

    internal static int Run(string[] args, Action list, Action<string> uninstall)
    {
        var verb = Verb.None;
        string? id = null;
        foreach (var arg in args)
        {
            var command = arg.ToUpperInvariant() switch
            {
                "U" or "UNINSTALL" => Verb.Uninstall,
                "L" or "LIST" => Verb.List,
                _ => Verb.None
            };

            // Accept one positional ID on either side of the command.
            if (command == Verb.None)
            {
                if (id != null) throw new FormatException("Too many parameters");
                id = arg;
                continue;
            }

            if (verb != Verb.None) throw new FormatException("Multiple commands specified");
            verb = command;
        }

        if (verb == Verb.None) throw new FormatException("No commands specified");
        if (verb == Verb.List) list();
        else uninstall(id ?? throw new FormatException("Missing ID parameter for what to uninstall"));
        return (int)ResultWin32.ERROR_SUCCESS;
    }

    private static void ListTweaks()
    {
        foreach (var result in Tweaks.GetConsoleOutput())
        {
            var converted = result.Select(x => new KeyValuePair<string, object?>(x.Key, x.Value)).ToList();
            Console.WriteLine(HelperTools.KeyValueListToConsoleOutput(converted, CultureInfo.InvariantCulture));
        }
    }

    [SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "The helper output is a fixed command-line protocol.")]
    private static void Uninstall(string id)
    {
        Console.WriteLine("Uninstalling " + id);
        var tweak = Tweaks.GetEntry(id) ?? throw new ArgumentException("Could not find a tweak with this name to uninstall");
        tweak.OnUninstall(true);
    }
}
