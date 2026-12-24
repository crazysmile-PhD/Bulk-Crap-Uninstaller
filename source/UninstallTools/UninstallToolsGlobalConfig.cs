#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using static System.Environment;
using static System.Environment.SpecialFolder;

namespace UninstallTools;

public static class UninstallToolsGlobalConfig
{
    public static string AppInfoCachePath { get; } = Path.Combine(GetFolderPath(LocalApplicationData), "BCUninstaller", "InfoCache.json");
    internal static string AssemblyLocation { get; } = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    internal static string WindowsDirectory { get; } = GetFolderPath(SpecialFolder.Windows);
    internal static IEnumerable<string> QuestionableDirectoryNames { get; } =
        ["install", "settings", "config", "configuration", "users", "data"];

    internal static IReadOnlyList<string> StockProgramFiles { get; } =
        new[] { GetFolderPath(ProgramFiles), GetFolderPath(ProgramFilesX86) }
            .Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // A program directory establishes location only. A Windows 11 ARM64 machine may
    // have native and emulated executables in the same folder.
    internal static bool InProgramFiles(string? path) =>
        StockProgramFiles.Any(root => PathTools.IsFilesystemPathInsideBasePath(root, path, true));

    internal static IEnumerable<string> JunkSearchDirs => JunkFolders.Paths;

    private static class JunkFolders
    {
        internal static readonly string[] Paths =
            new[] { GetFolderPath(Programs), GetFolderPath(CommonPrograms), GetFolderPath(ApplicationData),
                    GetFolderPath(CommonApplicationData), GetFolderPath(LocalApplicationData), RemovalLocations.LocalLow }
                .OfType<string>().Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static IReadOnlyList<string> CaptureProgramFileRoots(IEnumerable<string> customProgramFiles)
    {
        ArgumentNullException.ThrowIfNull(customProgramFiles);
        return StockProgramFiles.Concat(customProgramFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static List<DirectoryInfo> GetProgramFilesDirectories(IEnumerable<string> customProgramFiles,
        Action<Exception>? reportError = null)
    {
        var output = new List<DirectoryInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in StockProgramFiles) Add(path);
        foreach (var path in customProgramFiles) Add(path);
        AddPrograms(ApplicationData);
        AddPrograms(LocalApplicationData);
        AddPrograms(CommonApplicationData);
        return output;

        void AddPrograms(SpecialFolder folder)
        {
            var path = GetFolderPath(folder);
            if (Path.IsPathFullyQualified(path)) Add(Path.Combine(path, "Programs"));
        }

        void Add(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                    throw new IOException("Expected an absolute program directory.");
                var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if (!seen.Add(fullPath)) return;
                // DirectoryInfo.Exists also hides access errors. A partial inventory
                // must be reported before it can be used for cleanup.
                var attributes = File.GetAttributes(fullPath);
                if ((attributes & FileAttributes.Directory) == 0)
                    throw new IOException($"Program files root is not a directory: {path}");
                if ((attributes & FileAttributes.ReparsePoint) == 0) output.Add(new DirectoryInfo(fullPath));
            }
            catch (DirectoryNotFoundException) { }
            catch (FileNotFoundException) { }
            catch (Exception error) when (ExternalFailure.Path(error))
            {
                var failure = new IOException($"Failed to access program files root {path}: {error.Message}", error);
                Trace.WriteLine(failure);
                reportError?.Invoke(failure);
            }
        }
    }

    public static bool IsKnownFolder(string? path) => !string.IsNullOrEmpty(path) && RemovalLocations.Default.IsRoot(path);

    public static bool IsKnownFolder(DirectoryInfo directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return IsKnownFolder(directory.FullName);
    }

    public static bool IsSystemDirectory(DirectoryInfo directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return IsSystemDirectory(directory, directory.Attributes);
    }

    internal static bool IsSystemDirectory(DirectoryInfo directory, FileAttributes attributes) =>
        (attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0 ||
        !RemovalLocations.Default.Allows(directory.FullName, directory: true);

    public static bool IsSystemDirectory(string? installLocation)
    {
        if (string.IsNullOrEmpty(installLocation)) return false;
        try { return IsSystemDirectory(new DirectoryInfo(installLocation)); }
        catch (Exception error) when (ExternalFailure.Path(error))
        {
            Trace.WriteLine(error);
            return true;
        }
    }
}
