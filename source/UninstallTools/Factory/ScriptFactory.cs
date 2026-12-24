/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using UninstallTools.Properties;

namespace UninstallTools.Factory
{
    public class ScriptFactory : IIndependantUninstallerFactory
    {
        private static readonly PropertyInfo[] EntryProps = typeof(ApplicationUninstallerEntry)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanWrite && p.PropertyType == typeof(string))
            .ToArray();

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(
            ListGenerationProgress.ListGenerationCallback progressCallback)
            => GetUninstallerEntries(progressCallback, CancellationToken.None);

        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken)
        {
            if (!DiscoveryHelper.Script.TryQuery(out var records, cancellationToken)) return [];
            var results = new List<ApplicationUninstallerEntry>();

            foreach (var dataSet in records)
            {
                var entry = new ApplicationUninstallerEntry();

                foreach (var entryProp in EntryProps)
                {
                    if (!dataSet.TryGetValue(entryProp.Name, out var item) || string.IsNullOrEmpty(item))
                        continue;

                    try
                    {
                        entryProp.SetValue(entry, item, null);
                    }
                    catch (SystemException ex)
                    {
                        Trace.WriteLine(ex);
                    }
                }

                if (!entry.UninstallPossible && !entry.QuietUninstallPossible) continue;

                if (string.IsNullOrEmpty(entry.Publisher))
                    entry.Publisher = "Script";

                entry.IconBitmap = SystemIcons.Shield;

                results.Add(entry);
            }

            return results;
        }

        public string DisplayName => Localisation.Progress_AppStores_Templates;
    }
}