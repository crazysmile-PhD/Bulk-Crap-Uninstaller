#nullable enable
using System;
using System.IO;

namespace UninstallTools.Factory.InfoAdders;

internal sealed class InstallerQuietCommand(bool enabled) : IMissingInfoAdder
{
    public void AddMissingInformation(ApplicationUninstallerEntry target)
    {
        if (!enabled)
        {
            if (target.HasGeneratedQuietCommand) target.QuietUninstallString = null;
            return;
        }
        if (!string.IsNullOrWhiteSpace(target.QuietUninstallString) ||
            Junk.Finders.Drive.FactoryFile.RequiresProfilePrompt(target)) return;
        var path = target.UninstallerFullFilename;
        var command = target.UninstallString?.Trim();
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(command) ||
            !Path.IsPathFullyQualified(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            path.AsSpan().IndexOfAny('"', '\r', '\n') >= 0 ||
            !(command.Equals(path, StringComparison.OrdinalIgnoreCase) ||
              command.Equals($"\"{path}\"", StringComparison.OrdinalIgnoreCase))) return;
        if (target.UninstallerKind == UninstallerType.Unknown)
        {
            // This rule runs before the final classifier and only runs once.
            if (UninstallerTypeAdder.IsNsisUninstaller(path))
                target.SetInstallerKind(UninstallerType.Nsis, inferred: true);
            else if (UninstallerTypeAdder.GetUninstallerType(command) == UninstallerType.InnoSetup)
                target.SetInstallerKind(UninstallerType.InnoSetup, inferred: true);
        }
        var switches = target.UninstallerKind switch
        {
            UninstallerType.Nsis => "/S",
            UninstallerType.InnoSetup => "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
            _ => null
        };
        if (switches == null) return;
        target.SetQuietCommand($"\"{path}\" {switches}", generated: true);
    }

    public InfoAdderPriority Priority => InfoAdderPriority.Normal;

    public bool CanRun(ApplicationUninstallerEntry entry) =>
        !enabled ? entry.HasGeneratedQuietCommand :
        entry.UninstallerKind is UninstallerType.Nsis or UninstallerType.InnoSetup or UninstallerType.Unknown &&
        !entry.QuietUninstallPossible && entry.UninstallPossible;
}
