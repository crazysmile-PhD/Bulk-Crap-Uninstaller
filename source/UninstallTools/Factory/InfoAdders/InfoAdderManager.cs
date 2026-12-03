/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>Create the built-in adders in their equal-priority order.</summary>
        public static IEnumerable<IMissingInfoAdder> CreateDefaultInfoAdders(UninstallAutomationOptions automation)
        {
            if (automation == null) throw new ArgumentNullException(nameof(automation));
            // Preserve the previous discovery order for adders with the same priority.
            Func<IMissingInfoAdder>[] creators =
            {
                () => new AppExecutablesSearcher(),
                () => new BasicIconGetter(),
                () => new ExecutableAttributeExtractor(),
                () => new FastSizeGenerator(),
                () => new FileIconGetter(),
                () => new GenerateSteamHelperStrings(automation.Enabled),
                () => new InnoSetupQuietUninstallStringGenerator(automation.Enabled),
                () => new InstallDateAdder(),
                () => new InstallLocationGenerator(),
                () => new Is64BitGetter(),
                () => new KnownNameIconGetter(),
                () => new MsiInfoAdder(),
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

        /// <summary>
        /// Fill in information using the configured adders.
        /// </summary>
        public void AddMissingInformation(ApplicationUninstallerEntry target, bool skipRunLast = false)
        {
            var adders = _infoAdders.Where(x => !skipRunLast || x.Priority > InfoAdderPriority.RunLast).ToList();
            var valueIsDefaultCache = new Dictionary<string, bool>();

            // Checks if the value is default, buffering the result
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

                // If we can't check if the value is default, assume that it is to be safe
                return true;
            }

            for (var index = 0; index < adders.Count; index++)
            {
                var infoAdder = adders[index];
                var requirements = infoAdder.RequiredValueNames;

                //TODO prioritize ones with all values existing from same priority tier?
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

                // Only run the adder if it can actually fill in any missing values
                if (!infoAdder.AlwaysRun && !infoAdder.CanProduceValueNames.Any(IsValueDefault))
                    continue;

                infoAdder.AddMissingInformation(target);

                adders.Remove(infoAdder);

                // Remove items that might have changed from cache so they get recalculated
                foreach (var valueName in infoAdder.CanProduceValueNames)
                {
                    valueIsDefaultCache.Remove(valueName);

                    foreach (var relatedValueName in ApplicationUninstallerEntry.PropertyRelationships[valueName])
                        valueIsDefaultCache.Remove(relatedValueName);
                }

                // Retry all adders from the start if any of them succeeded
                index = -1;
            }
        }

        public void TryAddFieldInformation(ApplicationUninstallerEntry target, string targetValueName)
        {
            // TODO
            /*
             create copy list of adders
             similar logic to above
             try running whatever can add targetValueName
                if can't run any, check if any other adders can fill in the required values and try again
             */

            throw new NotImplementedException();
        }

        /// <summary>
        /// Copy missing property values
        /// </summary>
        /// <param name="baseEntry">Copy values to this object</param>
        /// <param name="entryToMerge">Copy from this object</param>
        public void CopyMissingInformation(ApplicationUninstallerEntry baseEntry, ApplicationUninstallerEntry entryToMerge)
        {
            ApplicationEntryMerger.CopyMissingInformation(baseEntry, entryToMerge);
        }
    }
}
