/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Threading;
using Klocman;
using Klocman.IO;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class FastSizeGenerator : IMissingInfoAdder
    {
        private readonly Func<string, bool> _canMeasure;
        private readonly Lazy<Func<string, FileSize?>> _sizeProvider;

        public FastSizeGenerator() : this(CancellationToken.None) { }

        internal FastSizeGenerator(CancellationToken cancellationToken) : this(
            path => Directory.Exists(path) && !UninstallToolsGlobalConfig.IsSystemDirectory(path),
            new Lazy<Func<string, FileSize?>>(() =>
            {
                var sizes = new DirectorySizeCache(cancellationToken);
                return path => sizes.GetBytes(path) is long bytes ? FileSize.FromBytes(bytes) : null;
            }))
        {
        }

        internal FastSizeGenerator(Func<string, bool> canMeasure, Lazy<Func<string, FileSize?>> sizeProvider)
        {
            _canMeasure = canMeasure ?? throw new ArgumentNullException(nameof(canMeasure));
            _sizeProvider = sizeProvider ?? throw new ArgumentNullException(nameof(sizeProvider));
        }

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (target.ConfirmedInstallLocation is { } path && Measure(path) is { } size)
                target.EstimatedSize = size;
        }

        internal FileSize? Measure(string path) => !string.IsNullOrWhiteSpace(path) && _canMeasure(path)
            ? _sizeProvider.Value(path) : null;

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.EstimatedSize == default && !string.IsNullOrEmpty(entry.ConfirmedInstallLocation);
    }
}
