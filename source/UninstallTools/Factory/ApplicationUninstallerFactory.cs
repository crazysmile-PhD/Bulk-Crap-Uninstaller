#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using Klocman.Extensions;
using Klocman.WindowsInstaller;
using Klocman.Tools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Properties;
using UninstallTools.Startup;

namespace UninstallTools.Factory
{
    public static class ApplicationUninstallerFactory
    {
        public static IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, Action<Exception> reportError)
            => GetUninstallerEntries(callback, options, reportError, CancellationToken.None);

        public static IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, Action<Exception> reportError, CancellationToken cancellationToken)
            => GetUninstallerEntries(callback, options, CreateDefaultIndependentFactories(options), reportError, cancellationToken);


        public static IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, IEnumerable<IIndependantUninstallerFactory> independentFactories,
            Action<Exception> reportError)
            => GetUninstallerEntries(callback, options, independentFactories, reportError, CancellationToken.None);

        internal static IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, IEnumerable<IIndependantUninstallerFactory> independentFactories,
            Action<Exception> reportError, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(options);
            var results = DiscoverEntries(callback, options, independentFactories, reportError, cancellationToken, out var notes);
            notes?.Apply(results, options.ReportNoteError ?? reportError, cancellationToken);
            return results;
        }

        // Callers with more cancellable work must publish the transfers only after accepting the scan.
        internal static IList<ApplicationUninstallerEntry> DiscoverEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, IEnumerable<IIndependantUninstallerFactory> independentFactories,
            Action<Exception> reportError, CancellationToken cancellationToken, out CustomNotesManager.NoteTransferSession? noteSession)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(callback);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(independentFactories);
            ArgumentNullException.ThrowIfNull(reportError);

            // MSI, independent sources, merging, enrichment and startup always run.
            var totalStepCount = 5 + (options.ScanRegistry ? 2 : 0) + (options.ScanDrives ? 1 : 0);
            var currentStep = 1;
            var customProgramFiles = options.CustomProgramFiles?.ToArray()
                ?? throw new ArgumentException("Custom program directories are required; use an empty collection when there are none", nameof(options));
            var startupSources = options.StartupSources?.ToArray() ?? throw new ArgumentException("Startup sources are required", nameof(options));
            var infoAdder = new InfoAdderManager(
                InfoAdderManager.CreateDefaultInfoAdders(options.GenerateQuietCommands, cancellationToken,
                    options.MeasureMissingSizes, options.LoadIcons),
                options.ReportRuleTiming);
            var drives = new PhysicalDriveMap();
            var appInfoCache = options.AppInfoCache;
            var notes = options.CustomNotes;
            noteSession = null;
            if (notes != null)
            {
                try { noteSession = notes.BeginTransferSession(); }
                catch (Exception ex) when (ex is not OperationCanceledException) { (options.ReportNoteError ?? reportError)(ex); }
            }
            Action<string?, string?>? recordNoteTransfer = noteSession == null ? null : noteSession.Record;

            var msiProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_MSI);
            callback(msiProgress);
            var msiGuidCount = 0;
            var msiCountFormat = CompositeFormat.Parse(Localisation.Progress_MSI_sub);
            var msiProducts = new List<Guid>();
            try
            {
                foreach (var product in MsiProduct.EnumerateProducts(cancellationToken))
                {
                    msiProducts.Add(product);
                    msiProgress.Inner = new ListGenerationProgress(0, -1,
                        string.Format(CultureInfo.CurrentCulture, msiCountFormat, ++msiGuidCount));
                    callback(msiProgress);
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                reportError(ex);
            }

            using (var concurrentFactory = new ConcurrentApplicationFactory((progress, stop) =>
                GetMiscUninstallerEntries(progress, independentFactories, reportError, recordNoteTransfer, stop), cancellationToken))
            {
                IList<ApplicationUninstallerEntry> results;
                if (options.ScanRegistry)
                {
                    var regProgress = new ListGenerationProgress(currentStep++, totalStepCount,
                        Localisation.Progress_Registry);
                    callback(regProgress);

                    var sw = Stopwatch.StartNew();
                    var registryFactory = new RegistryFactory(msiProducts);
                    results = registryFactory.GetUninstallerEntries(report =>
                    {
                        regProgress.Inner = report;
                        callback(regProgress);
                    }, reportError);
                    Trace.WriteLine($"[Performance] Factory {nameof(RegistryFactory)} took {sw.ElapsedMilliseconds}ms to finish");


                    if (appInfoCache != null)
                        ApplyCache(results, appInfoCache);

                    var installLocAddProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_GatherUninstallerInfo);
                    callback(installLocAddProgress);

                    infoAdder.AddMissingInformation(results, drives, null, true, report =>
                    {
                        installLocAddProgress.Inner = report;
                        callback(installLocAddProgress);
                    });
                }
                else
                {
                    results = new List<ApplicationUninstallerEntry>();
                }



                IList<ApplicationUninstallerEntry> driveResults;
                if (options.ScanDrives)
                {
                    var driveProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_DriveScan);
                    callback(driveProgress);

                    var sw = Stopwatch.StartNew();
                    var driveFactory = new DirectoryFactory(results,
                        options.AutoDetectCustomProgramFiles, options.AutoDetectScanRemovable, customProgramFiles);
                    driveResults = driveFactory.GetUninstallerEntries(report =>
                    {
                        driveProgress.Inner = report;
                        callback(driveProgress);
                    }, drives, reportError);
                    Trace.WriteLine($"[Performance] Factory {nameof(DirectoryFactory)} took {sw.ElapsedMilliseconds}ms to finish");
                }
                else
                {
                    driveResults = new List<ApplicationUninstallerEntry>();
                }


                var miscProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_AppStores);
                callback(miscProgress);
                var otherResults = concurrentFactory.GetResults(callback, miscProgress);


                var mergeProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_Merging);
                callback(mergeProgress);
                ApplicationEntryMerger.MergeResults(results, otherResults, report =>
                {
                    mergeProgress.Inner = report;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Stores;
                    callback(mergeProgress);
                }, recordNoteTransfer);

                var independentFolders = DirectoryFactory.IndependentFolders(driveResults, results);
                ApplicationEntryMerger.MergeResults(results, independentFolders, report =>
                {
                    mergeProgress.Inner = report;
                    report.CurrentCount += report.TotalCount;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Drives;
                    callback(mergeProgress);
                }, recordNoteTransfer);


                if (appInfoCache != null)
                    ApplyCache(results, appInfoCache);

                var infoAddProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_GeneratingInfo);
                callback(infoAddProgress);
                infoAdder.AddMissingInformation(results, drives, msiProducts, false, report =>
                {
                    infoAddProgress.Inner = report;
                    callback(infoAddProgress);
                });

                var startupsProgress = new ListGenerationProgress(currentStep, totalStepCount, Localisation.Progress_Startup);
                callback(startupsProgress);
                var i = 0;
                var startupEntries = new List<StartupEntryBase>();
                foreach (var source in startupSources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    startupsProgress.Inner = new ListGenerationProgress(i++, startupSources.Length, source.Name);
                    callback(startupsProgress);
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        startupEntries.AddRange(source.GetEntries(reportError));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        reportError(ex);
                    }
                }

                startupsProgress.Inner = new ListGenerationProgress(1, 1, Localisation.Progress_Merging);
                callback(startupsProgress);
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    AttachStartupEntries(results, startupEntries,
                        UninstallToolsGlobalConfig.CaptureProgramFileRoots(customProgramFiles));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    reportError(ex);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (appInfoCache != null)
                {
                    try
                    {
                        appInfoCache.Save(results, cancellationToken);
                    }
                    catch (SystemException e) when (e is not OperationCanceledException)
                    {
                        Trace.WriteLine(@"Failed to save cache: " + e);
                    }
                }
                return results;
            }
        }

        private static void ApplyCache(ICollection<ApplicationUninstallerEntry> entries, IApplicationInfoCache cache)
        {
            var hits = 0;
            foreach (var entry in entries)
                if (cache.TryApply(entry)) hits++;
            Trace.WriteLine($@"Cache hits: {hits}/{entries.Count}");
        }

        public static IEnumerable<IIndependantUninstallerFactory> CreateDefaultIndependentFactories(ApplicationDiscoveryOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return EnabledSources(options).Select(source => source.Create());
        }

        public static IEnumerable<string> GetRequiredHelperFileNames(ApplicationDiscoveryOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return EnabledSources(options).Where(source => source.Helper != null).Select(source => source.Helper!.FileName);
        }

        private static IEnumerable<(Func<IIndependantUninstallerFactory> Create, DiscoveryHelper? Helper)>
            EnabledSources(ApplicationDiscoveryOptions options)
        {
            if (options.ScanChocolatey) yield return (static () => new ChocolateyFactory(), null);
            if (options.ScanOculus) yield return (static () => new OculusFactory(), DiscoveryHelper.Oculus);
            if (options.ScanScoop) yield return (static () => new ScoopFactory(), null);
            if (options.ScanSteam) yield return (static () => new SteamFactory(), DiscoveryHelper.Steam);
            if (options.ScanStoreApps) yield return (() => new StoreAppFactory { LoadIcons = options.LoadIcons }, DiscoveryHelper.Store);
            if (options.ScanWinFeatures) yield return (static () => new WindowsFeatureFactory(), null);
        }

        internal static List<ApplicationUninstallerEntry> GetMiscUninstallerEntries(
            ListGenerationProgress.ListGenerationCallback progressCallback,
            IEnumerable<IIndependantUninstallerFactory> independentFactories, Action<Exception> reportError,
            Action<string?, string?>? recordNoteTransfer = null, CancellationToken cancellationToken = default)
        {
            var otherResults = new List<ApplicationUninstallerEntry>();

            cancellationToken.ThrowIfCancellationRequested();
            var miscFactories = new List<IIndependantUninstallerFactory>();
            foreach (var factory in independentFactories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                miscFactories.Add(factory);
            }

            var progressLock = new Lock();
            var progress = 0;
            foreach (var factory in miscFactories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sourceProgress = new ListGenerationProgress(progress++, miscFactories.Count, factory.DisplayName);
                progressCallback(sourceProgress);
                cancellationToken.ThrowIfCancellationRequested();
                ExceptionDispatchInfo? progressFailure = null;

                void ReportNestedProgress(ListGenerationProgress report)
                {
                    lock (progressLock)
                    {
                        progressFailure?.Throw();
                        cancellationToken.ThrowIfCancellationRequested();
                        var nested = new ListGenerationProgress(sourceProgress.CurrentCount, sourceProgress.TotalCount,
                            sourceProgress.Message) { Inner = report };
                        try
                        {
                            progressCallback(nested);
                        }
                        catch (Exception ex)
                        {
                            progressFailure = ExceptionDispatchInfo.Capture(ex);
                            throw;
                        }
                    }
                }

                try
                {
                    var sw = Stopwatch.StartNew();
                    var entries = factory is LocalPackageFactory packages
                        ? packages.Scan(reportError, cancellationToken)
                        : factory.GetUninstallerEntries(ReportNestedProgress, cancellationToken);
                    progressFailure?.Throw();
                    cancellationToken.ThrowIfCancellationRequested();
                    ApplicationEntryMerger.MergeResults(otherResults, entries.Select(e => e.ForDiscovery()).ToArray(),
                        null, recordNoteTransfer);
                    Trace.WriteLine($"[Performance] Factory {factory.GetType().Name} took {sw.ElapsedMilliseconds}ms to finish");
                }
                catch (Exception ex)
                {
                    progressFailure?.Throw();
                    if (ex is OperationCanceledException) throw;
                    cancellationToken.ThrowIfCancellationRequested();
                    reportError(ex);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return otherResults;
        }




        public static void AttachStartupEntries(IEnumerable<ApplicationUninstallerEntry> uninstallers,
            IEnumerable<StartupEntryBase> startupEntries, IReadOnlyCollection<string> programFileRoots)
        {

            StartupManager.AssignStartupEntries(uninstallers, startupEntries, programFileRoots);
        }
    }
}
