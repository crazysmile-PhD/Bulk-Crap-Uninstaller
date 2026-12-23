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

#nullable enable annotations

namespace ScriptHelper;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => HelperTools.RunCommand(() => Run(args, ListTweaks, Uninstall));

    internal static int Run(string[] args, Action list, Action<string> uninstall) =>
        ListCommands.Run(args, list, uninstall, windowsUpdate: false);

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
