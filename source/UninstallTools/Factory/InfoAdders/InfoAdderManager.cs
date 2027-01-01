#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UninstallTools.Uninstaller;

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

        private sealed class CachedMetadata(IApplicationInfoCache cache) : IMissingInfoAdder
        {
            // Providers previously received serial calls, even during parallel discovery.
            private readonly Lock _gate = new();
            public InfoAdderPriority Priority => InfoAdderPriority.RunDeadLast;
            public bool CanRun(ApplicationUninstallerEntry entry) => true;
            public void AddMissingInformation(ApplicationUninstallerEntry target)
            {
                lock (_gate) cache.TryApply(target);
            }
        }

        public static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands)
            => CreateDefaultInfoAdders(generateQuietCommands, CancellationToken.None);

        internal static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(bool generateQuietCommands,
            CancellationToken cancellationToken, bool measureMissingSizes = false, bool loadIcons = true,
            IApplicationInfoCache? cache = null)
        {
            if (loadIcons) yield return new BasicIconGetter();
            yield return new ExecutableAttributeExtractor();
            if (loadIcons) yield return new FileIconGetter();
            yield return new GenerateSteamHelperStrings();
            yield return new InstallerQuietCommand(generateQuietCommands);
            yield return new InstallLocationGenerator();
            yield return new Is64BitGetter();
            if (loadIcons) yield return new KnownNameIconGetter();
            yield return new MsiInfoAdder(cancellationToken);
            yield return new MsiUninstallStringGenerator();
            yield return new SimpleDeleteUninstallStringGenerator();
            yield return new UninstallerTypeAdder();
            yield return new VersionCleaner();
            yield return new WebBrowserMarker();
            // The cache key requires the final merged identity, version and location.
            // Restore display values once, before measuring any remaining missing sizes.
            if (cache != null) yield return new CachedMetadata(cache);
            if (measureMissingSizes) yield return new FastSizeGenerator(cancellationToken);
        }

        public void AddMissingInformation(ApplicationUninstallerEntry target, bool skipRunLast = false,
            IEnumerable<Guid>? msiProducts = null)
        {
            ArgumentNullException.ThrowIfNull(target);
            target.BeginDiscovery();
            ApplyRules(target, skipRunLast, msiProducts);
        }

        // Bulk discovery starts with fresh registry rows and resets reusable sources
        // before merging. Preserve the first pass when running the second pass.
        private void ApplyRules(ApplicationUninstallerEntry target, bool skipRunLast, IEnumerable<Guid>? msiProducts)
        {
            Span<bool> completed = _infoAdders.Length <= 64 ? stackalloc bool[_infoAdders.Length] : new bool[_infoAdders.Length];
            completed.Clear();

            for (var i = 0; i < _infoAdders.Length; i++)
            {
                var rule = _infoAdders[i];
                if (skipRunLast && rule.Priority <= InfoAdderPriority.RunLast) break;
                if (completed[i] || !rule.CanRun(target)) continue;

                rule.AddMissingInformation(target);
                completed[i] = true;
                i = -1;
            }

            if (msiProducts != null)
                target.IsValid = HasValidUninstaller(target, msiProducts);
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
                ApplyRules(entry, skipRunLast, msiProducts);
            }

            string GetRoot(ApplicationUninstallerEntry entry)
            {
                var path = entry.InstallLocation ?? entry.UninstallerLocation;
                return path != null && Klocman.WindowsCommands.IsDrivePath(path)
                    ? Path.GetPathRoot(path) ?? systemRoot : systemRoot;
            }
        }

        private static bool HasValidUninstaller(ApplicationUninstallerEntry target, IEnumerable<Guid> msiProducts)
        {
            // Store, package and folder actions are reconstructed from an identity at launch.
            // Their display command is not the executable to validate.
            if (target.Package != null || target.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus
                or UninstallerType.StoreApp or UninstallerType.SimpleDelete)
            {
                target.InteractiveCommandRejected = target.QuietCommandRejected = false;
                if (!target.CanUninstallInteractively && !target.QuietUninstallPossible) return false;
                var file = target.UninstallerFullFilename;
                return !string.IsNullOrEmpty(file) && (!Path.IsPathRooted(file) || File.Exists(file));
            }

            target.InteractiveCommandRejected = !UninstallManager.CanResolveCommand(target, target.UninstallString);
            target.QuietCommandRejected = !UninstallManager.CanResolveCommand(target, target.QuietUninstallString);
            if (target.CanGenerateMsiCommand) return msiProducts.Contains(target.BundleProviderKey);
            return target.CanUninstallInteractively || target.QuietUninstallPossible;
        }
    }
}
