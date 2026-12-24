#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using Klocman;
using UninstallTools.Factory;

namespace UninstallTools.Uninstaller;

// Display strings, cached properties and package descriptions are never executed.
// A new installation with the same name must be reviewed again.
internal sealed class PackageRemoval
{
    internal readonly record struct FileSnapshot
    {
        internal string Path { get; }
        private FileSystemGuard.Identity Identity { get; }

        internal FileSnapshot(string path)
        {
            Path = path;
            Identity = !FileSystemGuard.HasLink(path) && FileSystemGuard.ReadIdentity(path, false) is { } identity
                ? identity : throw new IOException("The package record or its manager is missing or redirected.");
        }

        internal void Verify(string? expected)
        {
            if (!string.Equals(expected, Path, StringComparison.OrdinalIgnoreCase) || this != new FileSnapshot(Path))
                throw new IOException("The package or its manager changed. Refresh the list.");
        }
    }

    private readonly string _id;
    private readonly FileSnapshot _manager;
    private readonly FileSnapshot _record;
    private readonly FileSnapshot? _manifest;
    private readonly bool _global;
    private readonly string _packageDirectory;

    internal PackageRemoval(DirectoryInfo folder, FileSnapshot manager, FileSnapshot record,
        FileSnapshot? scoopManifest = null, bool global = false)
    {
        _id = LocalPackageFactory.RequireId(folder.Name);
        _manager = manager;
        _record = record;
        _manifest = scoopManifest;
        _packageDirectory = folder.FullName;
        _global = global;
        if (_id.Equals(scoopManifest.HasValue ? "scoop" : "chocolatey", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The package manager cannot remove itself.");
    }

    // PowerShell is supplied by Windows 11. Never search PATH, load a profile or relax policy.
    private string Executable => _manifest.HasValue
        ? Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe")
        : _manager.Path;

    internal string DisplayCommand => _manifest.HasValue
        ? $"\"{Executable}\" -NoProfile -File \"{_manager.Path}\" uninstall {_id}" + (_global ? " --global" : string.Empty)
        : $"\"{_manager.Path}\" uninstall {_id} -y -r";

    internal ProcessStartInfo StartInfo()
    {
        if (!_manifest.HasValue) return StartInfo(PackageLocations.Chocolatey);
        var (user, global) = PackageLocations.Scoop();
        return StartInfo(user, global);
    }

    internal ProcessStartInfo StartInfo(string root, string? global = null)
    {
        var start = new ProcessStartInfo(Executable);
        if (_manifest is { } manifest)
        {
            ArgumentNullException.ThrowIfNull(global);
            CheckDirectory(Path.Combine(_global ? global : root, "apps", _id));
            _manager.Verify(ScoopFactory.Shim(root));
            _record.Verify(ScoopFactory.InstallRecord(new DirectoryInfo(_packageDirectory)));
            manifest.Verify(ScoopFactory.Manifest(_record.Path));
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-File");
            start.ArgumentList.Add(_manager.Path);
        }
        else
        {
            CheckDirectory(Path.Combine(root, "lib", _id));
            _manager.Verify(ChocolateyFactory.Executable(root));
            _record.Verify(ChocolateyFactory.Metadata(new DirectoryInfo(_packageDirectory)));
        }
        start.ArgumentList.Add("uninstall");
        start.ArgumentList.Add(_id);
        if (_global) start.ArgumentList.Add("--global");
        if (!_manifest.HasValue)
        {
            start.ArgumentList.Add("-y");
            start.ArgumentList.Add("-r");
        }
        return start;
    }

    private void CheckDirectory(string expected)
    {
        if (!string.Equals(_packageDirectory, expected, StringComparison.OrdinalIgnoreCase) ||
            FileSystemGuard.HasLink(_packageDirectory))
            throw new IOException("The selected package directory changed. Refresh the list.");
    }

    internal bool IsMissing()
    {
        try { File.GetAttributes(_packageDirectory); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return true; }
        return false;
    }
}
