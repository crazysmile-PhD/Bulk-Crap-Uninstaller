/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Klocman.Tools;

namespace UninstallTools.Factory
{
    internal static class ApplicationEntryPropertyMetadata
    {
        // This is also the copy order. Add a property deliberately when it is
        // safe to use for enrichment and merging; setters can update each other.
        private static readonly string[] PropertyNames =
        {
            nameof(ApplicationUninstallerEntry.DisplayName),
            nameof(ApplicationUninstallerEntry.AboutUrl),
            nameof(ApplicationUninstallerEntry.BundleProviderKey),
            nameof(ApplicationUninstallerEntry.Comment),
            nameof(ApplicationUninstallerEntry.CustomNote),
            nameof(ApplicationUninstallerEntry.DisplayIcon),
            nameof(ApplicationUninstallerEntry.DisplayVersion),
            nameof(ApplicationUninstallerEntry.EstimatedSize),
            nameof(ApplicationUninstallerEntry.InstallDate),
            nameof(ApplicationUninstallerEntry.InstallLocation),
            nameof(ApplicationUninstallerEntry.InstallSource),
            nameof(ApplicationUninstallerEntry.Is64Bit),
            nameof(ApplicationUninstallerEntry.ModifyPath),
            nameof(ApplicationUninstallerEntry.ParentKeyName),
            nameof(ApplicationUninstallerEntry.Publisher),
            nameof(ApplicationUninstallerEntry.QuietUninstallString),
            nameof(ApplicationUninstallerEntry.RatingId),
            nameof(ApplicationUninstallerEntry.RegistryKeyName),
            nameof(ApplicationUninstallerEntry.RegistryPath),
            nameof(ApplicationUninstallerEntry.StartupEntries),
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.UninstallerKind),
            nameof(ApplicationUninstallerEntry.UninstallerLocation),
            nameof(ApplicationUninstallerEntry.UninstallString),
            nameof(ApplicationUninstallerEntry.RawDisplayName),
            nameof(ApplicationUninstallerEntry.IconBitmap),
            nameof(ApplicationUninstallerEntry.SortedExecutables)
        };

        // These values must be copied together with UninstallerKind. The list is
        // explicit because a property's name does not determine its semantics.
        private static readonly HashSet<string> UninstallerPropertyNames = new(StringComparer.Ordinal)
        {
            nameof(ApplicationUninstallerEntry.QuietUninstallString),
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.UninstallerLocation),
            nameof(ApplicationUninstallerEntry.UninstallString)
        };

        internal static readonly IReadOnlyDictionary<string, CompiledPropertyInfo<ApplicationUninstallerEntry>> Properties = CreateProperties();

        internal static readonly IReadOnlyList<CompiledPropertyInfo<ApplicationUninstallerEntry>> UninstallerProperties = Properties
            .Where(x => UninstallerPropertyNames.Contains(x.Key)).Select(x => x.Value).ToArray();

        internal static readonly IReadOnlyList<CompiledPropertyInfo<ApplicationUninstallerEntry>> OtherProperties = Properties
            .Where(x => x.Key != nameof(ApplicationUninstallerEntry.UninstallerKind) && !UninstallerPropertyNames.Contains(x.Key))
            .Select(x => x.Value).ToArray();

        private static IReadOnlyDictionary<string, CompiledPropertyInfo<ApplicationUninstallerEntry>> CreateProperties()
        {
            var defaultValues = new ApplicationUninstallerEntry();
            return PropertyNames.ToDictionary(name => name, name =>
                {
                    var property = typeof(ApplicationUninstallerEntry).GetProperty(name,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException($"Application entry property '{name}' was not found.");
                    var compiled = property.CompileAccessors<ApplicationUninstallerEntry>();
                    compiled.Tag = compiled.CompiledGet(defaultValues);
                    return compiled;
                });
        }
    }
}
