using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Klocman.Extensions;
using Klocman.Native;
using Klocman.Tools;

namespace UninstallTools
{
    public static class UninstallToolsGlobalConfig
    {
        static UninstallToolsGlobalConfig()
        {
            AssemblyLocation = Assembly.GetExecutingAssembly().Location;
            if (AssemblyLocation.ContainsAny(new[] { ".dll", ".exe" }, StringComparison.OrdinalIgnoreCase))
                AssemblyLocation = PathTools.GetDirectory(AssemblyLocation);

            var dir = new DirectoryInfo(AssemblyLocation);
            if (dir.Name.StartsWith("win-x") && dir.Parent != null)
                dir = dir.Parent;
            AppLocation = dir.FullName;

            UninstallerAutomatizerPath = Path.Combine(AssemblyLocation, @"UninstallerAutomatizer.exe");
            UninstallerAutomatizerExists = File.Exists(UninstallerAutomatizerPath);

            QuestionableDirectoryNames = new[]
            {
                "install", "settings", "config", "configuration", "users", "data"
            };

            DirectoryNameBlacklist = new[]
            {
                "Microsoft", "Microsoft Games", "Temp", "Programs", "Common", "Common Files", "Clients", "Downloads",
                "Desktop", "Internet Explorer", "Windows", "Windows NT", "Windows Photo Viewer", "Windows Mail",
                "Windows Defender", "Windows Media Player", "Uninstall Information", "Reference Assemblies",
                "InstallShield Installation Information", "Installer", "winsxs", "WindowsApps", "DirectX", "DirectXRedist"
            };

            WindowsDirectory = WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_WINDOWS);

            StockProgramFiles = new[]
            {
                WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_PROGRAM_FILES),
                WindowsTools.GetProgramFilesX86Path()
            }.Distinct().ToList();

            AppInfoCachePath = Path.Combine(AssemblyLocation, "InfoCache.xml");

            _pf32 = WindowsTools.GetProgramFilesX86Path();
            _pf64 = WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_PROGRAM_FILES);
            if (string.IsNullOrWhiteSpace(_pf64) || PathTools.PathsEqual(_pf32, _pf64)) _pf64 = null;
        }

        public static string AppInfoCachePath { get; }




        internal static string AssemblyLocation { get; }
        internal static string AppLocation { get; }




        internal static IEnumerable<string> DirectoryNameBlacklist { get; }

        internal static IEnumerable<string> KnownFolderList => KnownDirectorySnapshot.Folders;

        internal static string WindowsDirectory { get; }




        internal static IEnumerable<string> JunkSearchDirs => JunkDirectorySnapshot.Folders;




        internal static IEnumerable<string> QuestionableDirectoryNames { get; }




        internal static IEnumerable<string> StockProgramFiles { get; }




        internal static IEnumerable<string> GetAllProgramFiles(IEnumerable<string> customProgramFiles)
        {
            if (customProgramFiles == null)
                return StockProgramFiles;

            return StockProgramFiles.Concat(customProgramFiles).ToList();
        }


        public static IReadOnlyList<string> CaptureProgramFileRoots(IEnumerable<string> customProgramFiles)
        {
            if (customProgramFiles == null) throw new ArgumentNullException(nameof(customProgramFiles));
            return GetAllProgramFiles(customProgramFiles).ToArray();
        }

        private static readonly string _pf64, _pf32;






        internal static List<DirectoryInfo> GetProgramFilesDirectories(IEnumerable<string> customProgramFiles, Action<Exception> reportError = null)
        {
            var pfDirectories = new List<string>(2);

            pfDirectories.Add(_pf32);
            if (_pf64 != null) pfDirectories.Add(_pf64);

            if (customProgramFiles != null)
                pfDirectories.AddRange(customProgramFiles.Where(x => !pfDirectories.Any(y => PathTools.PathsEqual(x, y))));

            pfDirectories.Add(Path.Combine(WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_APPDATA), "Programs"));
            pfDirectories.Add(Path.Combine(WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_LOCAL_APPDATA), "Programs"));
            pfDirectories.Add(Path.Combine(WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_COMMON_APPDATA), "Programs"));

            var output = new List<DirectoryInfo>(pfDirectories.Count);
            foreach (var directory in pfDirectories)
            {

                try
                {
                    // DirectoryInfo.Exists also returns false for access errors. Check the
                    // attributes explicitly so unreadable roots cannot look like missing ones.
                    var attributes = File.GetAttributes(directory);
                    if ((attributes & FileAttributes.Directory) == 0)
                        throw new IOException($"Program files root is not a directory: {directory}");
                    output.Add(new DirectoryInfo(directory));
                }
                catch (DirectoryNotFoundException) { }
                catch (FileNotFoundException) { }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var failure = new IOException($"Failed to access program files root {directory}: {ex.Message}", ex);
                    Trace.WriteLine(failure);
                    reportError?.Invoke(failure);
                }
            }

            return output;
        }




        public static MachineType IsPathInsideProgramFiles(string fullPath)
        {
            if (PathTools.IsFilesystemPathInsideBasePath(_pf32, fullPath, true))
                return MachineType.X86;
            if (_pf64 != null && PathTools.IsFilesystemPathInsideBasePath(_pf64, fullPath, true))
                return MachineType.X64;
            return MachineType.Unknown;
        }

        public static bool IsKnownFolder(string itemParentPath) => !string.IsNullOrEmpty(itemParentPath) &&
            KnownDirectorySnapshot.Normalized.Contains(PathTools.NormalizePath(itemParentPath));
        public static bool IsKnownFolder(DirectoryInfo dir)
        {
            ArgumentNullException.ThrowIfNull(dir);
            return IsKnownFolder(dir.FullName);
        }




        public static bool IsSystemDirectory(DirectoryInfo dir) => IsSystemDirectory(dir, dir.Attributes);

        internal static bool IsSystemDirectory(DirectoryInfo dir, FileAttributes attributes)
        {
            return (attributes & FileAttributes.System) == FileAttributes.System
                   || PathTools.IsFilesystemPathInsideBasePath(WindowsDirectory, dir.FullName, true)
                   || KnownDirectorySnapshot.DownloadsDirectory != null && PathTools.IsFilesystemPathInsideBasePath(KnownDirectorySnapshot.DownloadsDirectory, dir.FullName, true)
                   || DirectoryNameBlacklist.Any(y => y.Equals(dir.Name, StringComparison.InvariantCultureIgnoreCase));
        }




        public static bool IsSystemDirectory(string installLocation)
        {
            if (string.IsNullOrEmpty(installLocation)) return false;

            try
            {
                return IsSystemDirectory(new DirectoryInfo(installLocation));
            }
            catch (ArgumentException ex)
            {
                Trace.WriteLine(ex);

                return true;
            }
            catch (IOException ex)
            {
                Trace.WriteLine(ex);

                return true;
            }
        }

        public static string UninstallerAutomatizerPath { get; }
        public static bool UninstallerAutomatizerExists { get; }


        private static class KnownDirectorySnapshot
        {
            internal static readonly string DownloadsDirectory;
            internal static readonly IReadOnlyList<string> Folders;

            internal static readonly HashSet<string> Normalized;

            static KnownDirectorySnapshot()
            {
                var folders = Enum.GetValues<CSIDL>().Attempt(WindowsTools.GetEnvironmentPath)
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Attempt(Path.GetFullPath)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var downloads = KnownFolders.GetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"));
                if (!string.IsNullOrWhiteSpace(downloads))
                {
                    DownloadsDirectory = Path.GetFullPath(downloads);
                    folders.Add(DownloadsDirectory);
                }
                Folders = folders;
                Normalized = folders.Select(PathTools.NormalizePath).ToHashSet(StringComparer.InvariantCultureIgnoreCase);
            }
        }

        private static class JunkDirectorySnapshot
        {
            internal static readonly IReadOnlyList<string> Folders;

            static JunkDirectorySnapshot()
            {
                var localData = WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_LOCAL_APPDATA);
                var paths = new List<string>
                {
                    WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_PROGRAMS),
                    WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_COMMON_PROGRAMS),
                    WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_APPDATA),
                    WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_COMMON_APPDATA),
                    localData
                };
                var appDataParentDir = Path.GetDirectoryName(localData.TrimEnd('\\', '/', ' '));
                if (!string.IsNullOrEmpty(appDataParentDir))
                {
                    var lowDir = Path.Combine(appDataParentDir, "LocalLow");
                    if (Directory.Exists(lowDir)) paths.Add(lowDir);
                }
                var virtualStore = Path.Combine(localData, "VirtualStore");
                if (Directory.Exists(virtualStore)) paths.AddRange(Directory.GetDirectories(virtualStore));
                Folders = paths.Distinct().ToList();
            }
        }
    }
}