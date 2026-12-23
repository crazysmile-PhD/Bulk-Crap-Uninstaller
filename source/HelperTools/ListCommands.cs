using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Win32.Interop;

#nullable enable

namespace Klocman;

internal static class ListCommands
{
    private enum Verb { None, List, Uninstall }

    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "Retain the original invariant casing rules for each command line.")]
    internal static int Run(string[] args, Action list, Action<string> uninstall, bool windowsUpdate)
    {
        Exception Invalid(string message) => windowsUpdate ? new ArgumentException(message) : new FormatException(message);

        var verb = Verb.None;
        string? id = null;
        foreach (var arg in args)
        {
            var command = (windowsUpdate ? arg.ToLowerInvariant() : arg.ToUpperInvariant()) switch
            {
                "u" or "U" or "uninstall" or "UNINSTALL" => Verb.Uninstall,
                "l" or "L" or "list" or "LIST" => Verb.List,
                _ => Verb.None
            };
            if (command != Verb.None)
            {
                if (verb != Verb.None) throw Invalid("Multiple commands specified");
                verb = command;
                continue;
            }

            // Script accepts a single positional ID in either order. Updates require "uninstall <id>".
            if (windowsUpdate && verb != Verb.Uninstall) throw Invalid($"Unknown argument: {arg}");
            if (id != null) throw Invalid(windowsUpdate ? "Multiple UpdateIDs specified" : "Too many parameters");
            id = arg;
        }

        if (verb == Verb.None) throw Invalid("No commands specified");
        if (verb == Verb.List) list();
        else uninstall(id ?? throw Invalid(windowsUpdate ? "No UpdateID specified" : "Missing ID parameter for what to uninstall"));
        return (int)ResultWin32.ERROR_SUCCESS;
    }
}
