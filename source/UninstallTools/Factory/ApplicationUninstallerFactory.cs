/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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
            cancellationToken.ThrowIfCancellationRequested();
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (independentFactories == null) throw new ArgumentNullException(nameof(independentFactories));
            if (reportError == null) throw new ArgumentNullException(nameof(reportError));

            const int totalStepCount = 8;
            var currentStep = 1;
            var customProgramFiles = options.CustomProgramFiles?.ToArray()
                ?? throw new ArgumentException("Custom program directories are required; use an empty collection when there are none", nameof(options));
            var startupSources = options.StartupSources?.ToArray() ?? throw new ArgumentException("Startup sources are required", nameof(options));
            var infoAdder = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(options.Automation, cancellationToken));
            var drives = new PhysicalDriveMap();
            var appInfoCache = options.AppInfoCache;
            var notes = options.CustomNotes;
            CustomNotesManager.NoteTransferSession? noteSession = null;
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
                        ApplyCache(results, appInfoCache, recordNoteTransfer);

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
                        options.AutoDetectCustomProgramFiles, options.AutoDetectScanRemovable, customProgramFiles, recordNoteTransfer);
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

                ApplicationEntryMerger.MergeResults(results, driveResults, report =>
                {
                    mergeProgress.Inner = report;
                    report.CurrentCount += report.TotalCount;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Drives;
                    callback(mergeProgress);
                }, recordNoteTransfer);


                if (appInfoCache != null)
                    ApplyCache(results, appInfoCache, recordNoteTransfer);

                var infoAddProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_GeneratingInfo);
                callback(infoAddProgress);
                infoAdder.AddMissingInformation(results, drives, msiProducts, false, report =>
                {
                    infoAddProgress.Inner = report;
                    callback(infoAddProgress);
                });


                if (appInfoCache != null)
                {
                    foreach (var entry in results)
                        appInfoCache.TryCacheItem(entry);

                    try
                    {
                        appInfoCache.Save();
                    }
                    catch (SystemException e) when (e is not OperationCanceledException)
                    {
                        Trace.WriteLine(@"Failed to save cache: " + e);
                    }
                }


                var startupsProgress = new ListGenerationProgress(currentStep, totalStepCount, Localisation.Progress_Startup);
                callback(startupsProgress);
                var i = 0;
                var startupEntries = new List<StartupEntryBase>();
                foreach (var source in startupSources)
                {
                    startupsProgress.Inner = new ListGenerationProgress(i++, startupSources.Length, source.Name);
                    callback(startupsProgress);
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
                try
                {
                    AttachStartupEntries(results, startupEntries,
                        UninstallToolsGlobalConfig.GetAllProgramFiles(customProgramFiles).ToArray());
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    reportError(ex);
                }

                if (noteSession != null)
                {
                    IReadOnlyDictionary<string, string> snapshot;
                    try
                    {
                        snapshot = noteSession.Commit();
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        (options.ReportNoteError ?? reportError)(ex);
                        snapshot = noteSession.InitialSnapshot;
                    }
                    CustomNotesManager.ApplySnapshot(results, snapshot);
                }
                return results;
            }
        }

        private static void ApplyCache(ICollection<ApplicationUninstallerEntry> baseEntries, IApplicationInfoCache cache,
            Action<string?, string?>? recordNoteTransfer)
        {
            var hits = 0;
            foreach (var entry in baseEntries)
            {
                var matchedEntry = cache.TryGetCachedItem(entry);
                if (matchedEntry != null)
                {
                    ApplicationEntryMerger.CopyMissingInformation(entry, matchedEntry, recordNoteTransfer, copyNoteValue: false);
                    hits++;
                }
                else
                {
                    Debug.WriteLine("Cache miss: " + entry.DisplayName);
                }
            }
            Trace.WriteLine($@"Cache hits: {hits}/{baseEntries.Count}");
        }


        public static IEnumerable<IIndependantUninstallerFactory> CreateDefaultIndependentFactories(ApplicationDiscoveryOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return EnabledSources(options).Select(source => source.Create());
        }

        // Use the same registration and switches for inventory and the desktop cleanup guard.
        public static IEnumerable<string> GetRequiredHelperFileNames(ApplicationDiscoveryOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return EnabledSources(options).Where(source => source.Helper != null).Select(source => source.Helper!.FileName);
        }

        private static IEnumerable<(Func<IIndependantUninstallerFactory> Create, DiscoveryHelper? Helper)>
            EnabledSources(ApplicationDiscoveryOptions options)
        {
            // The merge order matters. Construct only enabled factories, and only during discovery.
            if (options.ScanChocolatey) yield return (static () => new ChocolateyFactory(), null);
            if (options.ScanOculus) yield return (static () => new OculusFactory(), DiscoveryHelper.Oculus);
            if (options.ScanPreDefined) yield return (static () => new PredefinedFactory(), null);
            if (options.ScanScoop) yield return (static () => new ScoopFactory(), null);
            if (options.ScanPreDefined) yield return (static () => new ScriptFactory(), DiscoveryHelper.Script);
            if (options.ScanSteam) yield return (static () => new SteamFactory(), DiscoveryHelper.Steam);
            if (options.ScanStoreApps) yield return (static () => new StoreAppFactory(), DiscoveryHelper.Store);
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
                    var entries = factory.GetUninstallerEntries(ReportNestedProgress, cancellationToken);
                    progressFailure?.Throw();
                    cancellationToken.ThrowIfCancellationRequested();
                    ApplicationEntryMerger.MergeResults(otherResults, entries, null, recordNoteTransfer);
                    Trace.WriteLine($"[Performance] Factory {factory.GetType().Name} took {sw.ElapsedMilliseconds}ms to finish");
                }
                catch (Exception ex)
                {
                    // Progress belongs to the caller, even when a source catches or wraps its failure.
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

            StartupManager.AssignStartupEntries(uninstallers
                .DoForEach(x => { if (x != null) x.StartupEntries = null; }), startupEntries, programFileRoots);
        }
    }
}
