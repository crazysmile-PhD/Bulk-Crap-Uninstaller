using System;
using System.Diagnostics;
using System.IO;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Factory;

namespace UninstallTools.Junk.Finders.Registry;

// Some registrations omit InstallLocation. Record corroborating evidence while the
// program still exists. Never promote this to an installation folder removal target.
internal static class RegistryInstallRoot
{
    internal static void Capture(ApplicationUninstallerEntry app)
    {
        app.CapturedRegistryRoot = null;
        app.CapturedRegistryExecutable = null;
        if (app.IsProtected || !app.IsRegistered || app.Package != null ||
            app.Registration is not { Protected: false, Command: { } command } ||
            app.DisplayIcon is not { } icon || app.UninstallerFullFilename is not { } uninstaller) return;
        try
        {
            using var key = app.OpenRegKey();
            if (key == null || !RegisteredAction.Matches(app, key) ||
                !string.Equals(ApplicationEntryTools.ExtractFullFilename(key.GetStringSafe(RegistryFactory.RegistryNameDisplayIcon)),
                    icon, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(ApplicationEntryTools.ExtractFullFilename(command), uninstaller, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(icon, uninstaller, StringComparison.OrdinalIgnoreCase) ||
                !VerifiedFile(icon) || !uninstaller.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !VerifiedFile(uninstaller) || Path.GetDirectoryName(icon) is not { } root ||
                !PathTools.PathsEqual(root, Path.GetDirectoryName(uninstaller)) ||
                app.ConfirmedInstallLocation is { } location && !PathTools.PathsEqual(root, location) ||
                !FolderRemoval.IsCandidate(root) || UninstallToolsGlobalConfig.IsSystemDirectory(root) ||
                !TargetedReferences.SafeName(Path.GetFileName(root)) || RecoveryData.IsProtectedPath(root)) return;
            // A separate icon can corroborate the folder only if the original executable's
            // product metadata and base name both match the registration.
            var executable = icon;
            if (!icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var name = app.DisplayNameTrimmed;
                if (!icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ||
                    !TargetedReferences.SafeName(name) || name.Length < 3 ||
                    !Path.GetFileName(root).Equals(name, StringComparison.OrdinalIgnoreCase)) return;
                executable = Path.Combine(root, name + ".exe");
                if (!VerifiedFile(executable) || executable.Equals(uninstaller, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(FileVersionInfo.GetVersionInfo(executable).ProductName, name, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            app.CapturedRegistryExecutable = executable;
            app.CapturedRegistryRoot = root;
        }
        catch (Exception error) when (ExternalFailure.Deployment(error) || error is InvalidDataException)
        {
            Trace.WriteLine(error.GetType().Name);
        }
    }

    private static bool VerifiedFile(string path) => WindowsCommands.IsDrivePath(path) &&
        File.Exists(path) &&
        !FileSystemGuard.HasLink(path) && FileSystemGuard.IsCanonicalPath(path);
}
