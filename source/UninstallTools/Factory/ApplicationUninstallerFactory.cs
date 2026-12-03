/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Klocman.Extensions;
using Klocman.IO;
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
            => GetUninstallerEntries(callback, options, CreateDefaultIndependentFactories(options), reportError);

        /// <summary>Find applications using the supplied independent discovery sources.</summary>
        public static IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback,
            ApplicationDiscoveryOptions options, IEnumerable<IIndependantUninstallerFactory> independentFactories,
            Action<Exception> reportError)
        {
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (independentFactories == null) throw new ArgumentNullException(nameof(independentFactories));
            if (reportError == null) throw new ArgumentNullException(nameof(reportError));

            const int totalStepCount = 8;
            var currentStep = 1;
            var customProgramFiles = options.CustomProgramFiles?.ToArray()
                ?? throw new ArgumentException("Custom program directories are required; use an empty collection when there are none", nameof(options));
            var startupSources = options.StartupSources?.ToArray() ?? throw new ArgumentException("Startup sources are required", nameof(options));
            var infoAdder = new InfoAdderManager(options.Automation);
            var appInfoCache = options.AppInfoCache;

            var concurrentFactory = new ConcurrentApplicationFactory(progress => GetMiscUninstallerEntries(progress, independentFactories, reportError));

            try
            {
                // Find msi products ---------------------------------------------------------------------------------------
                var msiProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_MSI);
                callback(msiProgress);
                var msiGuidCount = 0;
                var msiProducts = MsiTools.MsiEnumProducts().DoForEach(x =>
                {
                    msiProgress.Inner = new ListGenerationProgress(0, -1, string.Format(Localisation.Progress_MSI_sub, ++msiGuidCount));
                    callback(msiProgress);
                }).ToList();

                // Run some factories in a separate thread -----------------------------------------------------------------
                concurrentFactory.Start();
                // Start populating lookups now before they are needed since they can take a few seconds
                Task.Run(MsiTools.InitLookups);

                // Find stuff mentioned in registry ------------------------------------------------------------------------
                IList<ApplicationUninstallerEntry> registryResults;
                if (options.ScanRegistry)
                {
                    var regProgress = new ListGenerationProgress(currentStep++, totalStepCount,
                        Localisation.Progress_Registry);
                    callback(regProgress);

                    var sw = Stopwatch.StartNew();
                    var registryFactory = new RegistryFactory(msiProducts);
                    registryResults = registryFactory.GetUninstallerEntries(report =>
                    {
                        regProgress.Inner = report;
                        callback(regProgress);
                    });
                    Trace.WriteLine($"[Performance] Factory {nameof(RegistryFactory)} took {sw.ElapsedMilliseconds}ms to finish");

                    // Fill in install llocations for DirectoryFactory to improve speed and quality of results
                    if (appInfoCache != null)
                        ApplyCache(registryResults, appInfoCache);

                    var installLocAddProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_GatherUninstallerInfo);
                    callback(installLocAddProgress);

                    FactoryThreadedHelpers.GenerateMissingInformation(registryResults, infoAdder, null, true, report =>
                    {
                        installLocAddProgress.Inner = report;
                        callback(installLocAddProgress);
                    });
                }
                else
                {
                    registryResults = new List<ApplicationUninstallerEntry>();
                }

                // Look for entries on drives, based on info in registry. ----------------------------------------------------
                // Will introduce duplicates to already detected stuff. Need to check for duplicates with other entries later.
                IList<ApplicationUninstallerEntry> driveResults;
                if (options.ScanDrives)
                {
                    var driveProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_DriveScan);
                    callback(driveProgress);

                    var sw = Stopwatch.StartNew();
                    var driveFactory = new DirectoryFactory(registryResults,
                        options.AutoDetectCustomProgramFiles, options.AutoDetectScanRemovable, customProgramFiles);
                    driveResults = driveFactory.GetUninstallerEntries(report =>
                    {
                        driveProgress.Inner = report;
                        callback(driveProgress);
                    });
                    Trace.WriteLine($"[Performance] Factory {nameof(DirectoryFactory)} took {sw.ElapsedMilliseconds}ms to finish");
                }
                else
                {
                    driveResults = new List<ApplicationUninstallerEntry>();
                }

                // Join up with the thread ----------------------------------------------------------------------------------
                var miscProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_AppStores);
                callback(miscProgress);
                var otherResults = concurrentFactory.GetResults(callback, miscProgress);

                // Handle duplicate entries ----------------------------------------------------------------------------------
                var mergeProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_Merging);
                callback(mergeProgress);
                var mergedResults = registryResults.ToList();
                ApplicationEntryMerger.MergeResults(mergedResults, otherResults, report =>
                {
                    mergeProgress.Inner = report;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Stores;
                    callback(mergeProgress);
                });
                // Make sure to merge driveResults last
                ApplicationEntryMerger.MergeResults(mergedResults, driveResults, report =>
                {
                    mergeProgress.Inner = report;
                    report.CurrentCount += report.TotalCount;
                    report.TotalCount *= 2;
                    report.Message = Localisation.Progress_Merging_Drives;
                    callback(mergeProgress);
                });

                // Fill in any missing information -------------------------------------------------------------------------
                if (appInfoCache != null)
                    ApplyCache(mergedResults, appInfoCache);

                var infoAddProgress = new ListGenerationProgress(currentStep++, totalStepCount, Localisation.Progress_GeneratingInfo);
                callback(infoAddProgress);
                FactoryThreadedHelpers.GenerateMissingInformation(mergedResults, infoAdder, msiProducts, false, report =>
                {
                    infoAddProgress.Inner = report;
                    callback(infoAddProgress);
                });

                // Cache missing information to speed up future scans
                if (appInfoCache != null)
                {
                    foreach (var entry in mergedResults)
                        appInfoCache.TryCacheItem(entry);

                    try
                    {
                        appInfoCache.Save();
                    }
                    catch (SystemException e)
                    {
                        Trace.WriteLine(@"Failed to save cache: " + e);
                    }
                }

                // Detect startups and attach them to uninstaller entries ----------------------------------------------------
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
                    catch (Exception ex)
                    {
                        reportError(ex);
                    }
                }

                startupsProgress.Inner = new ListGenerationProgress(1, 1, Localisation.Progress_Merging);
                callback(startupsProgress);
                try
                {
                    AttachStartupEntries(mergedResults, startupEntries,
                        UninstallToolsGlobalConfig.GetAllProgramFiles(customProgramFiles).ToArray());
                }
                catch (Exception ex)
                {
                    reportError(ex);
                }

                return mergedResults;
            }
            finally
            {
                concurrentFactory.Dispose();
            }
        }

        private static void ApplyCache(ICollection<ApplicationUninstallerEntry> baseEntries, IApplicationInfoCache cache)
        {
            var hits = 0;
            foreach (var entry in baseEntries)
            {
                var matchedEntry = cache.TryGetCachedItem(entry);
                if (matchedEntry != null)
                {
                    ApplicationEntryMerger.CopyMissingInformation(entry, matchedEntry);
                    hits++;
                }
                else
                {
                    Debug.WriteLine("Cache miss: " + entry.DisplayName);
                }
            }
            Trace.WriteLine($@"Cache hits: {hits}/{baseEntries.Count}");
        }

        /// <summary>Create the built-in independent sources in their merge order.</summary>
        public static IEnumerable<IIndependantUninstallerFactory> CreateDefaultIndependentFactories(ApplicationDiscoveryOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));

            (bool Enabled, Func<IIndependantUninstallerFactory> Create)[] creators =
            {
                (options.ScanChocolatey, () => new ChocolateyFactory()),
                (options.ScanOculus, () => new OculusFactory()),
                (options.ScanPreDefined, () => new PredefinedFactory()),
                (options.ScanScoop, () => new ScoopFactory()),
                (options.ScanPreDefined, () => new ScriptFactory()),
                (options.ScanSteam, () => new SteamFactory()),
                (options.ScanStoreApps, () => new StoreAppFactory()),
                (options.ScanWinFeatures, () => new WindowsFeatureFactory()),
                (options.ScanWinUpdates, () => new WindowsUpdateFactory())
            };
            return creators.Where(x => x.Enabled).Attempt(x => x.Create());
        }

        internal static List<ApplicationUninstallerEntry> GetMiscUninstallerEntries(
            ListGenerationProgress.ListGenerationCallback progressCallback,
            IEnumerable<IIndependantUninstallerFactory> independentFactories, Action<Exception> reportError)
        {
            var otherResults = new List<ApplicationUninstallerEntry>();

            var miscFactories = independentFactories.ToList();

            var progress = 0;
            foreach (var kvp in miscFactories)
            {
                var sourceProgress = new ListGenerationProgress(progress++, miscFactories.Count, kvp.DisplayName);
                progressCallback(sourceProgress);
                try
                {
                    var sw = Stopwatch.StartNew();
                    var entries = kvp.GetUninstallerEntries(report =>
                    {
                        sourceProgress.Inner = report;
                        progressCallback(sourceProgress);
                    });
                    ApplicationEntryMerger.MergeResults(otherResults, entries, null);
                    Trace.WriteLine($"[Performance] Factory {kvp.GetType().Name} took {sw.ElapsedMilliseconds}ms to finish");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    reportError(ex);
                }
            }

            return otherResults;
        }

        /// <summary>
        /// Attach startup entries to uninstaller entries that are automatically detected as related.
        /// </summary>
        public static void AttachStartupEntries(IEnumerable<ApplicationUninstallerEntry> uninstallers,
            IEnumerable<StartupEntryBase> startupEntries, IReadOnlyCollection<string> programFileRoots)
        {
            // Using DoForEach to avoid multiple enumerations
            StartupManager.AssignStartupEntries(uninstallers
                .DoForEach(x => { if (x != null) x.StartupEntries = null; }), startupEntries, programFileRoots);
        }
    }
}