using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Linq;
using System.Runtime.InteropServices;
using SpecialFolder = System.Environment.SpecialFolder;

namespace Klocman;

// A root protects itself and its ancestors. A protected tree also blocks descendants.
// Application folders inside Program Files are legitimate. Files inside Windows are not.
internal sealed class RemovalLocations
{
    internal static string? LocalLow { get; } = KnownFolder(new Guid("a520a1a4-1780-4ff6-bd18-167343c5af16"));
    internal static RemovalLocations Default { get; } = new();
    private readonly HashSet<string> _roots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _trees = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> SharedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Files", "Program Files (x86)", "ProgramData", "Users", "Documents and Settings",
        "System Volume Information", "$Recycle.Bin", "Boot", "Recovery",
        "Microsoft", "Microsoft Games", "Temp", "Programs", "Common", "Common Files", "Clients", "Downloads",
        "Desktop", "Internet Explorer", "Windows", "Windows NT", "Windows Photo Viewer", "Windows Mail",
        "Windows Defender", "Windows Media Player", "Uninstall Information", "Reference Assemblies",
        "InstallShield Installation Information", "Installer", "winsxs", "WindowsApps", "DirectX", "DirectXRedist"
    };

    internal RemovalLocations(IEnumerable<string>? programRoots = null)
    {
        foreach (var folder in Enum.GetValues<SpecialFolder>())
            Add(Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify),
                folder is SpecialFolder.Windows or SpecialFolder.System or SpecialFolder.SystemX86);

        // .NET's SpecialFolder lacks these redirectable shell locations.
        Add(LocalLow, false);
        Add(KnownFolder(new Guid("374de290-123f-4565-9164-39c4925e467b")), true); // Downloads
        Add(KnownFolder(new Guid("3d644c9b-1fb8-4f30-9b45-f670235f79c0")), true); // Public Downloads
        Add(KnownFolder(new Guid("dfdf76a2-c82a-4d63-906a-5644ac457385")), false); // Public
        Add(KnownFolder(new Guid("4c5c32ff-bb9d-43b0-bf7d-1c2b59bbb10b")), false); // Saved games
        Add(KnownFolder(new Guid("1b3ea5dc-b587-4786-b4ef-bd1dc332aeae")), false); // Libraries
        Add(KnownFolder(new Guid("a52bba46-e9e1-435f-b3d9-28daa648c0f6")), false); // OneDrive
        AddBelow(Environment.GetEnvironmentVariable("PUBLIC"), "Favorites", false);
        AddBelow(Environment.GetFolderPath(SpecialFolder.UserProfile), "Downloads", true);
        AddBelow(Environment.GetFolderPath(SpecialFolder.LocalApplicationData), "Programs", false);
        AddBelow(Environment.GetFolderPath(SpecialFolder.ApplicationData), "Programs", false);
        AddBelow(Environment.GetFolderPath(SpecialFolder.CommonApplicationData), "Programs", false);
        AddBelow(Environment.GetFolderPath(SpecialFolder.ProgramFiles), "WindowsApps", true);
        AddBelow(Environment.GetFolderPath(SpecialFolder.ProgramFilesX86), "WindowsApps", true);
        // App names in Windows Error Reporting are neither unique nor reliable ownership evidence.
        AddBelow(Environment.GetFolderPath(SpecialFolder.LocalApplicationData), @"Microsoft\Windows\WER", true);
        AddBelow(Environment.GetFolderPath(SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER", true);
        // Package managers own these trees, including shims, shared caches and user data.
        AddBelow(Environment.GetFolderPath(SpecialFolder.UserProfile), "scoop", true);
        AddBelow(Environment.GetFolderPath(SpecialFolder.CommonApplicationData), "scoop", true);
        AddBelow(Environment.GetFolderPath(SpecialFolder.CommonApplicationData), "chocolatey", true);
        try
        {
            Add(PackageLocations.Chocolatey, true);
        }
        catch (Exception ex) when (ExternalFailure.Path(ex) || ex is InvalidDataException) { Trace.WriteLine(ex); }
        try
        {
            Add(Environment.GetEnvironmentVariable("SCOOP"), true);
            Add(Environment.GetEnvironmentVariable("SCOOP_GLOBAL"), true);
            var (user, global) = PackageLocations.Scoop();
            Add(user, true);
            Add(global, true);
        }
        catch (Exception ex) when (ExternalFailure.Path(ex) || ex is InvalidDataException or JsonException) { Trace.WriteLine(ex); }
        Add(Path.GetTempPath(), false);
        Add(AppContext.BaseDirectory, true);
        if (programRoots != null)
            foreach (var root in programRoots) Add(root, false);
    }

    internal static string? KnownFolder(Guid id)
    {
        const uint doNotVerify = 0x4000;
        var status = SHGetKnownFolderPath(in id, doNotVerify, IntPtr.Zero, out var result);
        try { return status == 0 ? Marshal.PtrToStringUni(result) : null; }
        finally { Marshal.FreeCoTaskMem(result); }
    }

    private void AddBelow(string? parent, string child, bool tree)
    {
        if (!string.IsNullOrWhiteSpace(parent)) Add(Path.Combine(parent, child), tree);
    }

    private void Add(string? folder, bool tree)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) return;
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (tree) _trees.Add(path + Path.DirectorySeparatorChar);
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if (!_roots.Add(current)) break;
    }

    internal bool IsRoot(string path) => _roots.Contains(Path.TrimEndingDirectorySeparator(path));

    internal bool Allows(string? path, bool directory)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':' || path.AsSpan(2).Contains(':') ||
            path.AsSpan().ContainsAny('"', '\0', '/')) return false;
        try
        {
            path = Path.TrimEndingDirectorySeparator(path);
            if (Path.GetDirectoryName(path) == null || path[^1] is '.' or ' ' ||
                path.Contains(".\\", StringComparison.Ordinal) || path.Contains(" \\", StringComparison.Ordinal) ||
                !string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return false;
            return !IsRoot(path) && !(directory && SharedNames.Contains(Path.GetFileName(path))) &&
                   !_trees.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) &&
                   !InstallerFolders.Contains(directory ? path : Path.GetDirectoryName(path)!, includeParents: true);
        }
        catch (Exception ex) when (ExternalFailure.Path(ex))
        {
            return false;
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
}
