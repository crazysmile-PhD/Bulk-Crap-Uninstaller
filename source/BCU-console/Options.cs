#nullable enable
using System;
using UninstallTools.Junk.Confidence;

namespace Bcu.CommandLine;

internal enum Command { Help, List, Export, Uninstall }
internal enum OutputFormat { Default, Json, Xml }

// Parse the whole invocation before discovering anything. In particular, silently
// ignoring a misspelled --dry-run would turn a preview into a real uninstall.
internal sealed record Options(Command Action, string? File = null, OutputFormat Format = OutputFormat.Default,
    bool Quiet = false, bool Unattended = false, bool Verbose = false, bool MeasureSizes = false,
    bool DryRun = false, bool ReviewLeftovers = false, ConfidenceLevel? MinimumConfidence = null)
{
    internal static Options? Parse(ReadOnlySpan<string> args, bool redirected)
    {
        if (args.IsEmpty) return new(Command.Help);
        foreach (var arg in args)
            if (arg is "/?" || arg.Equals("--help", StringComparison.OrdinalIgnoreCase)) return new(Command.Help);
        var action = args[0].ToUpperInvariant() switch
        {
            "HELP" => Command.Help,
            "LIST" => Command.List,
            "EXPORT" => Command.Export,
            "UNINSTALL" => Command.Uninstall,
            _ => (Command?)null
        };
        if (action == null) return null;
        if (action == Command.Help) return new(Command.Help);

        var uninstall = action == Command.Uninstall;
        string? file = null;
        var format = OutputFormat.Default;
        var quiet = false;
        var unattended = false;
        var verbose = false;
        var sizes = false;
        var preview = false;
        var review = false;
        ConfidenceLevel? minimum = null;
        foreach (var arg in args[1..])
        {
            if (string.IsNullOrWhiteSpace(arg)) return null;
            if (arg[0] is not ('/' or '-'))
            {
                if (action == Command.List || file != null) return null;
                file = arg;
                continue;
            }
            switch (arg.ToUpperInvariant())
            {
                case "/Q" when !quiet: quiet = true; break;
                case "/U" when !unattended: unattended = true; break;
                case "/V" when !verbose: verbose = true; break;
                case "/N" or "--DRY-RUN" when uninstall && !preview: preview = true; break;
                case "--MEASURE-SIZES" when !uninstall && !sizes: sizes = true; break;
                case "/F=JSON" or "--FORMAT=JSON" when !uninstall && format == OutputFormat.Default:
                    format = OutputFormat.Json;
                    break;
                case "/F=XML" or "--FORMAT=XML" when !uninstall && format == OutputFormat.Default:
                    format = OutputFormat.Xml;
                    break;
                case "/J" when uninstall && !review: review = true; break;
                default:
                    if (!uninstall || review || !arg.StartsWith("/J=", StringComparison.OrdinalIgnoreCase))
                        return null;
                    var name = arg.AsSpan(3);
                    if (!Enum.TryParse<ConfidenceLevel>(name, true, out var level) ||
                        !name.Equals(Enum.GetName(level), StringComparison.OrdinalIgnoreCase)) return null;
                    review = true;
                    minimum = level;
                    break;
            }
        }

        if (action != Command.List && file == null) return null;
        // A real cleanup needs a second interactive review. Never discover that
        // the caller cannot confirm it after already removing applications.
        if (uninstall && !preview && ((redirected && !unattended) || (review && unattended))) return null;
        return new(action.Value, file, format, quiet, unattended, verbose, sizes, preview, review, minimum);
    }
}
