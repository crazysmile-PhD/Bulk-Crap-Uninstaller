/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class InfoAdderManager
    {
        private readonly IMissingInfoAdder[] _infoAdders;

        public InfoAdderManager(bool generateQuietCommands) : this(CreateDefaultInfoAdders(generateQuietCommands)) { }

        public InfoAdderManager(IEnumerable<IMissingInfoAdder> infoAdders)
        {
            ArgumentNullException.ThrowIfNull(infoAdders);
            _infoAdders = infoAdders.OrderByDescending(x => x.Priority).ToArray();
        }

        public static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands)
            => CreateDefaultInfoAdders(generateQuietCommands, CancellationToken.None);

        internal static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands,
            CancellationToken cancellationToken)
            =>
            [
                new AppExecutablesSearcher(),
                new BasicIconGetter(),
                new ExecutableAttributeExtractor(),
                new FastSizeGenerator(cancellationToken),
                new FileIconGetter(),
                new GenerateSteamHelperStrings(),
                new InstallerQuietCommand(generateQuietCommands),
                new InstallDateAdder(),
                new InstallLocationGenerator(),
                new Is64BitGetter(),
                new KnownNameIconGetter(),
                new MsiInfoAdder(cancellationToken),
                new MsiUninstallStringGenerator(),
                new QuietUninstallStringCopier(),
                new SimpleDeleteUninstallStringGenerator(),
                new UninstallerSearcher(),
                new UninstallerTypeAdder(),
                new VersionCleaner(),
                new WebBrowserMarker()
            ];

        public void AddMissingInformation(ApplicationUninstallerEntry target, bool skipRunLast = false)
        {
            ArgumentNullException.ThrowIfNull(target);
            Span<bool> completed = _infoAdders.Length <= 64 ? stackalloc bool[_infoAdders.Length] : new bool[_infoAdders.Length];
            completed.Clear();

            // Each rule runs at most once. A change can enable a higher-priority rule
            // (for example resolving a path can reveal an executable and its publisher).
            for (var i = 0; i < _infoAdders.Length; i++)
            {
                var rule = _infoAdders[i];
                if (skipRunLast && rule.Priority <= InfoAdderPriority.RunLast) break;
                if (completed[i] || !rule.CanRun(target)) continue;

                rule.AddMissingInformation(target);
                completed[i] = true;
                i = -1;
            }
        }

#nullable enable annotations
        internal void AddMissingInformation(IList<ApplicationUninstallerEntry> entries, PhysicalDriveMap drives,
            IList<Guid>? msiProducts, bool skipRunLast, ListGenerationProgress.ListGenerationCallback progressCallback)
        {
            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
            var buckets = drives.Group(entries, GetRoot);
            ThreadedWorkSpreader.Run<ApplicationUninstallerEntry, object?>(buckets, _ => null,
                entry => entry.DisplayName ?? entry.RatingId ?? string.Empty, Enrich, progressCallback);

            void Enrich(ApplicationUninstallerEntry entry, object? _)
            {
                AddMissingInformation(entry, skipRunLast);
                if (msiProducts != null)
                    entry.IsValid = HasValidUninstaller(entry, msiProducts);
            }

            string GetRoot(ApplicationUninstallerEntry entry)
            {
                var path = entry.InstallLocation ?? entry.UninstallerLocation;
                if (!string.IsNullOrEmpty(path))
                {
                    try { return new DirectoryInfo(path).Root.Name; }
                    catch (SystemException ex) { Trace.WriteLine(ex); }
                }
                return systemRoot;
            }
        }
#nullable restore annotations

        private static bool HasValidUninstaller(ApplicationUninstallerEntry target, IEnumerable<Guid> msiProducts)
        {
            if (string.IsNullOrEmpty(target.UninstallerFullFilename))
                return false;

            bool isPathRooted;
            try
            {
                isPathRooted = Path.IsPathRooted(target.UninstallerFullFilename);
            }
            catch (ArgumentException)
            {
                isPathRooted = false;
            }

            if (isPathRooted && File.Exists(target.UninstallerFullFilename))
                return true;

            if (target.UninstallerKind == UninstallerType.Msiexec)
                return msiProducts.Contains(target.BundleProviderKey);

            return !isPathRooted;
        }
    }
}
