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
    public sealed class FastSizeGenerator : IMissingInfoAdder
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
            if (string.IsNullOrEmpty(target.InstallLocation) || !_canMeasure(target.InstallLocation)) return;

            var size = _sizeProvider.Value(target.InstallLocation);
            if (size.HasValue)
                target.EstimatedSize = size.Value;
        }

        public string[] RequiredValueNames { get; } = { nameof(ApplicationUninstallerEntry.InstallLocation) };
        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;
        public string[] CanProduceValueNames { get; } = { nameof(ApplicationUninstallerEntry.EstimatedSize) };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunLast;
    }
}
