/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Klocman.Tools;

// Windows uninstall strings and icon registrations can contain an unquoted path
// with spaces. Split only the program, leaving the argument syntax to its owner.
internal sealed class ProcessStartCommand(string fileName, string arguments)
{
    private static readonly SearchValues<char> Delimiters = SearchValues.Create(" \t,;");
    internal string FileName { get; } = fileName.Trim().Trim('"');
    internal string Arguments { get; } = arguments.Trim();

    internal static bool TryParse(string? command, [NotNullWhen(true)] out ProcessStartCommand? result)
    {
        result = null;
        var text = command.AsSpan().Trim();
        if (text.IsEmpty || text.IndexOfAny('\0', '\r', '\n') >= 0) return false;

        ReadOnlySpan<char> file;
        ReadOnlySpan<char> args;
        if (text[0] == '"')
        {
            var end = text[1..].IndexOf('"') + 1;
            if (end <= 1) return false;
            file = text[1..end].Trim();
            args = text[(end + 1)..];
            if (file.IsEmpty || (!args.IsEmpty && !Delimiters.Contains(args[0]) && args[0] is not ('/' or '-')))
                return false;
        }
        else
        {
            var end = FindProgramEnd(text);
            file = text[..end];
            args = text[end..];
            if (file.IsEmpty || file.Contains('"')) return false;
        }
        result = new ProcessStartCommand(file.ToString(), args.TrimStart().ToString());
        return true;
    }

    private static int FindProgramEnd(ReadOnlySpan<char> text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var length = text[start..].IndexOfAny(Delimiters);
            if (length < 0) break;
            var index = start + length;
            var prefix = text[..index];
            var extension = Path.GetExtension(prefix);
            if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".com", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".ico", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".msp", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
                return index;
            if (start == 0 && !prefix.ContainsAny('\\', '/') && char.IsWhiteSpace(text[index])) return index;
            start = index + 1;
        }
        return text.Length;
    }

    internal static ProcessStartCommand Parse(string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return TryParse(command, out var result) ? result : throw new FormatException();
    }

    public override string ToString() => Arguments.Length == 0 ? $"\"{FileName}\"" : $"\"{FileName}\" {Arguments}";

    internal ProcessStartInfo ToProcessStartInfo() => new(FileName, Arguments) { UseShellExecute = true };
}
