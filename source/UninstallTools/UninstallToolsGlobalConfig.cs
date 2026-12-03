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

        /// <summary>
        ///     Path to directory this assembly sits in.
        /// </summary>
        internal static string AssemblyLocation { get; }
        internal static string AppLocation { get; }

        /// <summary>
        ///     Directory names that should be ignored for safety.
        /// </summary>
        internal static IEnumerable<string> DirectoryNameBlacklist { get; }

        internal static IEnumerable<string> KnownFolderList => KnownDirectorySnapshot.Folders;

        internal static string WindowsDirectory { get; }

        /// <summary>
        ///     Directories that can contain program junk.
        /// </summary>
        internal static IEnumerable<string> JunkSearchDirs => JunkDirectorySnapshot.Folders;

        /// <summary>
        ///     Directory names that probably aren't top-level or contain applications.
        /// </summary>
        internal static IEnumerable<string> QuestionableDirectoryNames { get; }

        /// <summary>
        ///     Built-in program files paths.
        /// </summary>
        internal static IEnumerable<string> StockProgramFiles { get; }

        /// <summary>
        ///     Directiories containing programs, both built in "Program Files" and user-defined ones. Fast.
        /// </summary>
        internal static IEnumerable<string> GetAllProgramFiles(IEnumerable<string> customProgramFiles)
        {
            if (customProgramFiles == null)
                return StockProgramFiles;

            return StockProgramFiles.Concat(customProgramFiles).ToList();
        }

        /// <summary>Capture program roots used to protect shared install directories.</summary>
        public static IReadOnlyList<string> CaptureProgramFileRoots(IEnumerable<string> customProgramFiles)
        {
            if (customProgramFiles == null) throw new ArgumentNullException(nameof(customProgramFiles));
            return GetAllProgramFiles(customProgramFiles).ToArray();
        }

        private static readonly string _pf64, _pf32;

        /// <summary>
        ///     Get a list of directiories containing programs. Optionally user-defined directories are added.
        ///     The boolean value is true if the directory is confirmed to contain 64bit applications, false if 32bit.
        /// </summary>
        /// <param name="customProgramFiles">User-defined directories for this operation.</param>
        internal static List<DirectoryInfo> GetProgramFilesDirectories(IEnumerable<string> customProgramFiles)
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
                // Ignore missing or inaccessible directories
                try
                {
                    var di = new DirectoryInfo(directory);
                    if (di.Exists)
                        output.Add(di);
                }
                catch (Exception ex)
                {
                    Debug.Fail("Failed to open dir", ex.Message);
                }
            }

            return output;
        }

        /// <summary>
        /// Check if the path is inside of 64 or 32 bit program files
        /// </summary>
        public static MachineType IsPathInsideProgramFiles(string fullPath)
        {
            if (fullPath.StartsWith(_pf32, StringComparison.InvariantCultureIgnoreCase))
                return MachineType.X86;
            if (_pf64 != null && fullPath.StartsWith(_pf64, StringComparison.InvariantCultureIgnoreCase))
                return MachineType.X64;
            return MachineType.Unknown;
        }

        public static bool IsKnownFolder(string itemParentPath) => KnownFolderList.Any(y => PathTools.PathsEqual(y, itemParentPath));
        public static bool IsKnownFolder(DirectoryInfo dir) => KnownFolderList.Any(y => PathTools.PathsEqual(y, dir.FullName));

        /// <summary>
        ///     Check if dir is a system directory and should be left alone.
        /// </summary>
        public static bool IsSystemDirectory(DirectoryInfo dir)
        {
            return (dir.Attributes & FileAttributes.System) == FileAttributes.System
                   || dir.FullName.StartsWith(WindowsDirectory, StringComparison.OrdinalIgnoreCase)
                   || KnownDirectorySnapshot.DownloadsDirectory != null && dir.FullName.StartsWith(KnownDirectorySnapshot.DownloadsDirectory, StringComparison.OrdinalIgnoreCase)
                   || DirectoryNameBlacklist.Any(y => y.Equals(dir.Name, StringComparison.InvariantCultureIgnoreCase));
        }

        /// <summary>
        ///     Check if dir is a system directory and should be left alone.
        /// </summary>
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
                // Treat this as a no-touch directory just to be safe
                return true;
            }
            catch (IOException ex)
            {
                Trace.WriteLine(ex);
                // Treat this as a no-touch directory just to be safe
                return true;
            }
        }

        public static string UninstallerAutomatizerPath { get; }
        public static bool UninstallerAutomatizerExists { get; }

        // These environment snapshots perform filesystem or shell work and are independent of settings capture.
        private static class KnownDirectorySnapshot
        {
            internal static readonly string DownloadsDirectory;
            internal static readonly IReadOnlyList<string> Folders;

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