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
using Klocman.Extensions;

namespace UninstallTools.Factory.InfoAdders
{
    public class InfoAdderManager
    {
        private readonly IMissingInfoAdder[] _infoAdders;

        public InfoAdderManager(UninstallAutomationOptions automation) : this(CreateDefaultInfoAdders(automation)) { }

        public InfoAdderManager(IEnumerable<IMissingInfoAdder> infoAdders)
        {
            if (infoAdders == null) throw new ArgumentNullException(nameof(infoAdders));
            _infoAdders = infoAdders.OrderByDescending(x => x.Priority).ToArray();
        }


        public static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(UninstallAutomationOptions automation)
            => CreateDefaultInfoAdders(automation, CancellationToken.None);

        internal static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(UninstallAutomationOptions automation,
            CancellationToken cancellationToken)
        {
            if (automation == null) throw new ArgumentNullException(nameof(automation));

            Func<IMissingInfoAdder>[] creators =
            {
                () => new AppExecutablesSearcher(),
                () => new BasicIconGetter(),
                () => new ExecutableAttributeExtractor(),
                () => new FastSizeGenerator(cancellationToken),
                () => new FileIconGetter(),
                () => new GenerateSteamHelperStrings(automation.Enabled),
                () => new InnoSetupQuietUninstallStringGenerator(automation.Enabled),
                () => new InstallDateAdder(),
                () => new InstallLocationGenerator(),
                () => new Is64BitGetter(),
                () => new KnownNameIconGetter(),
                () => new MsiInfoAdder(cancellationToken),
                () => new MsiUninstallStringGenerator(),
                () => new NsisQuietUninstallStringGenerator(automation.Enabled, automation.KillStuck,
                    automation.HelperExists, automation.HelperPath),
                () => new PredefinedAppQuietUninstallStringGenerator(),
                () => new QuietUninstallStringCopier(),
                () => new SimpleDeleteUninstallStringGenerator(),
                () => new UninstallerSearcher(),
                () => new UninstallerTypeAdder(),
                () => new VersionCleaner(),
                () => new WebBrowserMarker()
            };
            return creators.Attempt(create => create());
        }




        public void AddMissingInformation(ApplicationUninstallerEntry target, bool skipRunLast = false)
        {
            var adders = _infoAdders.Where(x => !skipRunLast || x.Priority > InfoAdderPriority.RunLast).ToList();
            var valueIsDefaultCache = new Dictionary<string, bool>();


            bool IsValueDefault(string key)
            {
                if (valueIsDefaultCache.TryGetValue(key, out var valIsDefault))
                    return valIsDefault;

                if (ApplicationEntryPropertyMetadata.Properties.TryGetValue(key, out var property))
                {
                    valIsDefault = Equals(property.CompiledGet(target), property.Tag);
                    valueIsDefaultCache.Add(key, valIsDefault);

                    return valIsDefault;
                }


                return true;
            }

            for (var index = 0; index < adders.Count; index++)
            {
                var infoAdder = adders[index];
                var requirements = infoAdder.RequiredValueNames;


                if (requirements.Any())
                {
                    if (infoAdder.RequiresAllValues)
                    {
                        if (infoAdder.RequiredValueNames.Any(IsValueDefault))
                            continue;
                    }
                    else
                    {
                        if (infoAdder.RequiredValueNames.All(IsValueDefault))
                            continue;
                    }
                }


                if (!infoAdder.AlwaysRun && !infoAdder.CanProduceValueNames.Any(IsValueDefault))
                    continue;

                infoAdder.AddMissingInformation(target);

                adders.Remove(infoAdder);


                foreach (var valueName in infoAdder.CanProduceValueNames)
                {
                    valueIsDefaultCache.Remove(valueName);

                    foreach (var relatedValueName in ApplicationUninstallerEntry.PropertyRelationships[valueName])
                        valueIsDefaultCache.Remove(relatedValueName);
                }


                index = -1;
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

        public void TryAddFieldInformation(ApplicationUninstallerEntry target, string targetValueName)
        {








            throw new NotImplementedException();
        }






        public void CopyMissingInformation(ApplicationUninstallerEntry baseEntry, ApplicationUninstallerEntry entryToMerge)
        {
            ApplicationEntryMerger.CopyMissingInformation(baseEntry, entryToMerge);
        }
    }
}
