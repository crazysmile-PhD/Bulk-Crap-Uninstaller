/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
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

        private readonly Action<string, int, TimeSpan>? _report;

        public InfoAdderManager(IEnumerable<IMissingInfoAdder> infoAdders, Action<string, int, TimeSpan>? report = null)
        {
            ArgumentNullException.ThrowIfNull(infoAdders);
            _report = report;
            if (report != null) infoAdders = infoAdders.Select(static rule => new TimedRule(rule));
            _infoAdders = infoAdders.OrderByDescending(x => x.Priority).ToArray();
        }

        // Only instrument verbose scans. Total worker time can exceed elapsed time.
        private sealed class TimedRule(IMissingInfoAdder rule) : IMissingInfoAdder
        {
            private int _count;
            private long _elapsed;
            public InfoAdderPriority Priority => rule.Priority;
            public bool CanRun(ApplicationUninstallerEntry entry) => rule.CanRun(entry);

            public void AddMissingInformation(ApplicationUninstallerEntry target)
            {
                var start = Stopwatch.GetTimestamp();
                rule.AddMissingInformation(target);
                Interlocked.Add(ref _elapsed, Stopwatch.GetTimestamp() - start);
                Interlocked.Increment(ref _count);
            }

            internal void Report(Action<string, int, TimeSpan> report)
            {
                if (_count != 0) report(rule.GetType().Name, _count, Stopwatch.GetElapsedTime(0, _elapsed));
                _count = 0;
                _elapsed = 0;
            }
        }

        public static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands)
            => CreateDefaultInfoAdders(generateQuietCommands, CancellationToken.None);

        internal static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands,
            CancellationToken cancellationToken, bool measureMissingSizes = false)
        {
            List<IMissingInfoAdder> rules =
            [
                new AppExecutablesSearcher(),
                new BasicIconGetter(),
                new ExecutableAttributeExtractor(),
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
                new UninstallerTypeAdder(),
                new VersionCleaner(),
                new WebBrowserMarker()
            ];
            if (measureMissingSizes) rules.Add(new FastSizeGenerator(cancellationToken));
            return rules;
        }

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

        internal void AddMissingInformation(IList<ApplicationUninstallerEntry> entries, PhysicalDriveMap drives,
            IList<Guid>? msiProducts, bool skipRunLast, ListGenerationProgress.ListGenerationCallback progressCallback)
        {
            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
            var buckets = drives.Group(entries, GetRoot);
            ThreadedWorkSpreader.Run<ApplicationUninstallerEntry, object?>(buckets, _ => null,
                entry => entry.DisplayName ?? entry.RatingId ?? string.Empty, Enrich, progressCallback);
            if (_report != null)
                foreach (var rule in _infoAdders) ((TimedRule)rule).Report(_report);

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
