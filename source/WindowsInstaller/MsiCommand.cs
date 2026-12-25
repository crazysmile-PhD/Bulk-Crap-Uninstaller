using System;
using System.IO;

namespace Klocman.WindowsInstaller;

// Recognize only a direct Windows Installer invocation. Never search a vendor's
// arguments, or infer a product from the name of a bootstrapper's cache folder.
internal static class MsiCommand
{
    private static readonly string SystemHost = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
    private static readonly string WowHost = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "msiexec.exe");

    internal static bool IsHost(string? command) =>
        TrySplitHost(command.AsSpan(), out var host, out _) && IsSystemHost(host);

    internal static bool IsHostName(ReadOnlySpan<char> file)
    {
        var name = Path.GetFileName(file);
        return name.Equals("msiexec", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase);
    }

    // The same policy is used to offer a quiet operation and to launch it.
    internal static bool Targets(string? command, Guid expected)
    {
        if (expected == Guid.Empty || !TrySplitHost(command.AsSpan(), out var host, out var args) ||
            !IsSystemHost(host)) return false;

        var found = false;
        while (!args.IsEmpty)
        {
            var token = Next(ref args);
            if (IsDisplayOption(token)) continue;
            if (found || token.Length < 2 || token[0] is not ('/' or '-')) return false;

            var option = token[1..];
            scoped ReadOnlySpan<char> value;
            if (option.Equals("uninstall", StringComparison.OrdinalIgnoreCase) ||
                option.Equals("package", StringComparison.OrdinalIgnoreCase))
                value = Next(ref args);
            else if (option[0] is 'i' or 'I' or 'x' or 'X')
                value = option.Length == 1 ? Next(ref args) : option[1..];
            else
                return false;

            if (value.Length > 1 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
            if (!Guid.TryParseExact(value, "B", out var code) || code != expected) return false;
            found = true;
        }
        return found;
    }

    private static bool IsDisplayOption(ReadOnlySpan<char> token) =>
        token.Equals("/qn", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("/qb", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("/qb!", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("/quiet", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("/passive", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("/norestart", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("REBOOT=ReallySuppress", StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<char> Next(scoped ref ReadOnlySpan<char> text)
    {
        var end = text.IndexOfAny(' ', '\t');
        var token = end < 0 ? text : text[..end];
        text = end < 0 ? default : text[end..].TrimStart();
        return token;
    }

    private static bool TrySplitHost(ReadOnlySpan<char> command, out ReadOnlySpan<char> host, out ReadOnlySpan<char> args)
    {
        host = args = default;
        var text = command.Trim();
        if (text.IsEmpty || text.IndexOfAny('\0', '\r', '\n') >= 0) return false;
        if (text[0] == '"')
        {
            var end = text[1..].IndexOf('"') + 1;
            if (end == 0 || (end + 1 < text.Length && text[end + 1] is not (' ' or '\t'))) return false;
            host = text[1..end];
            args = text[(end + 1)..].TrimStart();
        }
        else
        {
            host = Next(ref text);
            args = text;
        }
        return true;
    }

    private static bool IsSystemHost(ReadOnlySpan<char> file) =>
        file.Equals("msiexec", StringComparison.OrdinalIgnoreCase) ||
        file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
        file.Equals(SystemHost, StringComparison.OrdinalIgnoreCase) ||
        file.Equals(WowHost, StringComparison.OrdinalIgnoreCase) ||
        file.Equals(@"%SystemRoot%\System32\msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
        file.Equals(@"%windir%\System32\msiexec.exe", StringComparison.OrdinalIgnoreCase);
}
