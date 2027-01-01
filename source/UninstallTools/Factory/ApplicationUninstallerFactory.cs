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
            var currentStep = 0;

            void Report(ListGenerationProgress stage, ListGenerationProgress? detail = null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                stage.Inner = detail;
                callback(stage);
                cancellationToken.ThrowIfCancellationRequested();
            }

            ListGenerationProgress StartStage(string message)
            {
                var stage = new ListGenerationProgress(++currentStep, totalStepCount, message);
                Report(stage);
                return stage;
            }

            var customProgramFiles = options.CustomProgramFiles?.ToArray()
                ?? throw new ArgumentException("Custom program directories are required; use an empty collection when there are none", nameof(options));
            var startupSources = options.StartupSources?.ToArray() ?? throw new ArgumentException("Startup sources are required", nameof(options));
            var infoAdder = new InfoAdderManager(
                InfoAdderManager.CreateDefaultInfoAdders(options.GenerateQuietCommands, cancellationToken,
                    options.MeasureMissingSizes, options.LoadIcons, options.AppInfoCache),
                options.ReportRuleTiming);
            var drives = new PhysicalDriveMap();
            var notes = options.CustomNotes;
            noteSession = null;
            if (notes != null)
            {
                try { noteSession = notes.BeginTransferSession(); }
                catch (Exception ex) when (ex is not OperationCanceledException) { (options.ReportNoteError ?? reportError)(ex); }
            }
            Action<string?, string?>? recordNoteTransfer = noteSession == null ? null : noteSession.Record;

            var msiProgress = StartStage(Localisation.Progress_MSI);
            var msiCountFormat = CompositeFormat.Parse(Localisation.Progress_MSI_sub);
            var msiProducts = new List<Guid>();
            try
            {
                foreach (var product in MsiProduct.EnumerateProducts(cancellationToken))
                {
                    msiProducts.Add(product);
                    Report(msiProgress, new ListGenerationProgress(0, -1,
                        string.Format(CultureInfo.CurrentCulture, msiCountFormat, msiProducts.Count)));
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
                    var regProgress = StartStage(Localisation.Progress_Registry);
                    var sw = Stopwatch.StartNew();
                    var registryFactory = new RegistryFactory(msiProducts);
                    results = registryFactory.GetUninstallerEntries(report => Report(regProgress, report), reportError);
                    Trace.WriteLine($"[Performance] Factory {nameof(RegistryFactory)} took {sw.ElapsedMilliseconds}ms to finish");

                    var locations = StartStage(Localisation.Progress_GatherUninstallerInfo);
                    infoAdder.AddMissingInformation(results, drives, null, true, report => Report(locations, report));
                }
                else results = [];

                IList<ApplicationUninstallerEntry> driveResults = [];
                if (options.ScanDrives)
                {
                    var driveProgress = StartStage(Localisation.Progress_DriveScan);
                    var sw = Stopwatch.StartNew();
                    var driveFactory = new DirectoryFactory(results,
                        options.AutoDetectCustomProgramFiles, options.AutoDetectScanRemovable, customProgramFiles);
                    driveResults = driveFactory.GetUninstallerEntries(report => Report(driveProgress, report), drives, reportError);
                    Trace.WriteLine($"[Performance] Factory {nameof(DirectoryFactory)} took {sw.ElapsedMilliseconds}ms to finish");
                }

                var miscProgress = StartStage(Localisation.Progress_AppStores);
                var otherResults = concurrentFactory.GetResults(callback, miscProgress);

                var mergeProgress = StartStage(Localisation.Progress_Merging);
                ApplicationEntryMerger.MergeResults(results, otherResults, report =>
                {
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Stores;
                    Report(mergeProgress, report);
                }, recordNoteTransfer);

                var independentFolders = DirectoryFactory.IndependentFolders(driveResults, results);
                ApplicationEntryMerger.MergeResults(results, independentFolders, report =>
                {
                    report.CurrentCount += report.TotalCount;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Drives;
                    Report(mergeProgress, report);
                }, recordNoteTransfer);

                var infoProgress = StartStage(Localisation.Progress_GeneratingInfo);
                infoAdder.AddMissingInformation(results, drives, msiProducts, false, report => Report(infoProgress, report));

                var startupsProgress = StartStage(Localisation.Progress_Startup);
                var startupEntries = new List<StartupEntryBase>();
                for (var i = 0; i < startupSources.Length; i++)
                {
                    var source = startupSources[i];
                    Report(startupsProgress, new ListGenerationProgress(i, startupSources.Length, source.Name));
                    try
                    {
                        startupEntries.AddRange(source.GetEntries(reportError));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        reportError(ex);
                    }
                }

                Report(startupsProgress, new ListGenerationProgress(1, 1, Localisation.Progress_Merging));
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
                if (options.AppInfoCache is { } appInfoCache)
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
