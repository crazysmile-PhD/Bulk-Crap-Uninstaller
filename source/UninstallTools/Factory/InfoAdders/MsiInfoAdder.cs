/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman.WindowsInstaller;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class MsiInfoAdder : IMissingInfoAdder
    {
        private readonly ConcurrentDictionary<Guid, MsiProduct> _products = new();
        private readonly CancellationToken _cancellationToken;

        internal MsiPackage.LookupTimings? Timings { get; init; }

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
            // The normal directory scanner already covers a registered location.
            if (string.IsNullOrWhiteSpace(target.InstallLocation))
                ApplyComponents(target, product.GetComponents(_cancellationToken, Timings));
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind == UninstallerType.Msiexec && entry.BundleProviderKey != Guid.Empty &&
            (string.IsNullOrEmpty(entry.RawDisplayName) || string.IsNullOrEmpty(entry.DisplayVersion) ||
             string.IsNullOrEmpty(entry.Publisher) || string.IsNullOrEmpty(entry.InstallLocation) ||
             string.IsNullOrEmpty(entry.InstallSource) || string.IsNullOrEmpty(entry.UninstallerFullFilename) ||
             string.IsNullOrEmpty(entry.DisplayIcon) || string.IsNullOrEmpty(entry.WebsiteText) || entry.InstallDate == default);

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
            if (string.IsNullOrEmpty(entry.WebsiteText) &&
                (product.GetProperty("HelpLink") ?? product.GetProperty("URLUpdateInfo") ?? product.GetProperty("URLInfoAbout")) is { } url)
                entry.WebsiteText = url;
            if (entry.InstallDate == default && DateTime.TryParseExact(product.GetProperty("InstallDate"), "yyyyMMdd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var installed))
                entry.InstallDate = installed;
        }

        internal static void ApplyComponents(ApplicationUninstallerEntry entry, IReadOnlyCollection<string> files)
        {
            if (files.Count == 0) return;
            entry.InstallerFiles = files;
            var executables = files.Where(static path => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                                                         !UninstallToolsGlobalConfig.IsSystemDirectory(Path.GetDirectoryName(path)))
                .Select(static path => new FileInfo(path)).ToArray();
            if (executables.Length == 0) return;

            // Components can also belong to shared runtimes. Do not infer a
            // single application root from the shortest or busiest directory.
            var location = executables[0].DirectoryName;
            if (location != null && Path.GetDirectoryName(location) != null &&
                executables.All(file => string.Equals(file.DirectoryName, location, StringComparison.OrdinalIgnoreCase)))
                entry.InferInstallLocation(location);

            var combined = entry.SortedExecutables is { Length: > 0 } existing
                ? executables.Concat(existing.Select(static path => new FileInfo(path)))
                    .DistinctBy(static file => file.FullName, StringComparer.OrdinalIgnoreCase)
                : executables.AsEnumerable();
            entry.SortedExecutables = AppExecutablesSearcher.SortListExecutables(combined, entry.DisplayName)
                .Select(static file => file.FullName).ToArray();
        }
    }
}
