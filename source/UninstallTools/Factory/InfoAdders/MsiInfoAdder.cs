/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using System.Threading;
using Klocman.WindowsInstaller;

namespace UninstallTools.Factory.InfoAdders
{
    public sealed class MsiInfoAdder : IMissingInfoAdder
    {
        private readonly ConcurrentDictionary<Guid, MsiProduct> _products = new();
        private readonly CancellationToken _cancellationToken;

        public MsiInfoAdder() : this(CancellationToken.None) { }

        internal MsiInfoAdder(CancellationToken cancellationToken) => _cancellationToken = cancellationToken;

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (target.UninstallerKind != UninstallerType.Msiexec || target.BundleProviderKey == Guid.Empty) return;
            _cancellationToken.ThrowIfCancellationRequested();
            var product = _products.GetOrAdd(target.BundleProviderKey, static id => new MsiProduct(id));
            if (!product.IsInstalled) return;

            ApplyProperties(target, product);
            if (string.IsNullOrWhiteSpace(target.InstallLocation) || target.SortedExecutables == null)
                ApplyFiles(target, product.GetFiles(_cancellationToken));
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerKind),
            nameof(ApplicationUninstallerEntry.BundleProviderKey)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;
        public string[] CanProduceValueNames { get; } =  {
            nameof(ApplicationUninstallerEntry.RawDisplayName),
            nameof(ApplicationUninstallerEntry.DisplayVersion),
            nameof(ApplicationUninstallerEntry.Publisher),
            nameof(ApplicationUninstallerEntry.InstallLocation),
            nameof(ApplicationUninstallerEntry.InstallSource),
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.DisplayIcon),
            nameof(ApplicationUninstallerEntry.AboutUrl),
            nameof(ApplicationUninstallerEntry.InstallDate)
        };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunFirst;

        internal static void ApplyProperties(ApplicationUninstallerEntry entry, MsiProduct product)
        {
            // MSI fallbacks are ordered. Never replace a usable version string with the packed integer.
            if (string.IsNullOrEmpty(entry.RawDisplayName) &&
                (product.GetProperty("InstalledProductName") ?? product.GetProperty("ProductName")) is { } name)
                entry.RawDisplayName = name;
            if (string.IsNullOrEmpty(entry.DisplayVersion) &&
                (product.GetProperty("VersionString") ?? product.GetProperty("Version")) is { } version)
                entry.DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(version);
            if (string.IsNullOrEmpty(entry.Publisher) && product.GetProperty("Publisher") is { } publisher)
                entry.Publisher = publisher;
            if (string.IsNullOrEmpty(entry.InstallLocation) && product.GetProperty("InstallLocation") is { } location)
                entry.InstallLocation = location;
            if (string.IsNullOrEmpty(entry.InstallSource) && product.GetProperty("InstallSource") is { } source)
                entry.InstallSource = source;
            if (string.IsNullOrEmpty(entry.UninstallerFullFilename) && product.GetProperty("LocalPackage") is { } package)
                entry.UninstallerFullFilename = package;
            if (string.IsNullOrEmpty(entry.DisplayIcon) && product.GetProperty("ProductIcon") is { } icon)
                entry.DisplayIcon = icon;
            if (string.IsNullOrEmpty(entry.AboutUrl) &&
                (product.GetProperty("HelpLink") ?? product.GetProperty("URLUpdateInfo") ?? product.GetProperty("URLInfoAbout")) is { } url)
                entry.AboutUrl = url;
            if (entry.InstallDate == default && DateTime.TryParseExact(product.GetProperty("InstallDate"), "yyyyMMdd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var installed))
                entry.InstallDate = installed;
        }

        private static void ApplyFiles(ApplicationUninstallerEntry entry, IReadOnlyCollection<string> files)
        {
            if (files.Count == 0) return;
            var executables = files.Where(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (executables.Length > 0)
            {
                var addedInstallLocation = false;
                if (string.IsNullOrWhiteSpace(entry.InstallLocation))
                {
                    var bestGuess = executables.GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
                                               .Where(x => !string.IsNullOrEmpty(x.Key) && !UninstallToolsGlobalConfig.IsSystemDirectory(x.Key))
                                               .OrderByDescending(x => UninstallToolsGlobalConfig.IsPathInsideProgramFiles(x.Key))
                                               .ThenBy(x => x.Key?.Length)
                                               .FirstOrDefault();

                    if (!string.IsNullOrEmpty(bestGuess?.Key))
                    {
                        entry.InstallLocation = bestGuess.Key;
                        addedInstallLocation = true;
                    }
                }

                var executablesToSort = executables.Select(x => new FileInfo(x));

                if (entry.SortedExecutables != null) executablesToSort = executablesToSort.Concat(entry.SortedExecutables.Select(x => new FileInfo(x)));

                if (addedInstallLocation) executablesToSort = executablesToSort.Concat(AppExecutablesSearcher.ScanDirectory(new DirectoryInfo(entry.InstallLocation!)).ExecutableFiles);

                entry.SortedExecutables = AppExecutablesSearcher.SortListExecutables(executablesToSort.DistinctBy(x => x.FullName, StringComparer.OrdinalIgnoreCase), entry.DisplayName)
                                                                .Select(x => x.FullName).ToArray();
            }

            if (string.IsNullOrWhiteSpace(entry.InstallLocation))
            {
                var bestGuess = files
                                     .Where(Path.HasExtension)
                                     .GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
                                     .Where(x => !string.IsNullOrEmpty(x.Key) && !UninstallToolsGlobalConfig.IsSystemDirectory(x.Key))
                                     .OrderByDescending(x => UninstallToolsGlobalConfig.IsPathInsideProgramFiles(x.Key))
                                     .ThenByDescending(x => x.Count())
                                     .ThenBy(x => x.Key?.Length)
                                     .FirstOrDefault();

                if (!string.IsNullOrEmpty(bestGuess?.Key))
                    entry.InstallLocation = bestGuess.Key;
            }
        }
    }
}
