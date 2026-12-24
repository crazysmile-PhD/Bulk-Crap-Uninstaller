#nullable enable
using System;
using System.IO;

namespace UninstallTools.Factory.InfoAdders;

// Only add documented switches to a bare, fully qualified installer. Existing
// arguments can select an installation, profile or language and must survive.
internal sealed class InstallerQuietCommand(bool enabled) : IMissingInfoAdder
{
    public void AddMissingInformation(ApplicationUninstallerEntry target)
    {
        if (!enabled || target.QuietUninstallPossible) return;
        var switches = target.UninstallerKind switch
        {
            UninstallerType.Nsis => "/S",
            UninstallerType.InnoSetup => "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
            _ => null
        };
        if (switches == null) return;
        var path = target.UninstallerFullFilename;
        var command = target.UninstallString?.Trim();
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(command) ||
            !Path.IsPathFullyQualified(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            path.AsSpan().IndexOfAny('"', '\r', '\n') >= 0 ||
            !(command.Equals(path, StringComparison.OrdinalIgnoreCase) ||
              command.Equals($"\"{path}\"", StringComparison.OrdinalIgnoreCase))) return;
        target.QuietUninstallString = $"\"{path}\" {switches}";
    }

    public string[] RequiredValueNames { get; } =
        [nameof(ApplicationUninstallerEntry.UninstallString), nameof(ApplicationUninstallerEntry.UninstallerKind)];
    public bool RequiresAllValues => true;
    public bool AlwaysRun => false;
    public string[] CanProduceValueNames { get; } = [nameof(ApplicationUninstallerEntry.QuietUninstallString)];
    public InfoAdderPriority Priority => InfoAdderPriority.Normal;
}
