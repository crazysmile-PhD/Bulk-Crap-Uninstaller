/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using Klocman.WindowsInstaller;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class MsiInfoAdder : IMissingInfoAdder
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
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind == UninstallerType.Msiexec && entry.BundleProviderKey != Guid.Empty &&
            (string.IsNullOrEmpty(entry.RawDisplayName) || string.IsNullOrEmpty(entry.DisplayVersion) ||
             string.IsNullOrEmpty(entry.Publisher) || string.IsNullOrEmpty(entry.InstallLocation) ||
             string.IsNullOrEmpty(entry.InstallSource) ||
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
            if (string.IsNullOrEmpty(entry.DisplayIcon) && product.GetProperty("ProductIcon") is { } icon)
                entry.DisplayIcon = icon;
            if (string.IsNullOrEmpty(entry.WebsiteText) &&
                (product.GetProperty("HelpLink") ?? product.GetProperty("URLUpdateInfo") ?? product.GetProperty("URLInfoAbout")) is { } url)
                entry.WebsiteText = url;
            if (entry.InstallDate == default && DateTime.TryParseExact(product.GetProperty("InstallDate"), "yyyyMMdd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var installed))
                entry.InstallDate = installed;
        }
    }
}
