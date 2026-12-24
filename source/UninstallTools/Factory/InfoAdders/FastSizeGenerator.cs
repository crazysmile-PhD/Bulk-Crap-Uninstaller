/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Klocman.Extensions;
using Klocman.IO;
using Scripting;
using File = System.IO.File;

namespace UninstallTools.Factory.InfoAdders
{
    public class FastSizeGenerator : IMissingInfoAdder
    {
        private readonly Func<string, bool> _canMeasure;
        private readonly Lazy<Func<string, FileSize?>> _sizeProvider;

        public FastSizeGenerator() : this(CancellationToken.None) { }

        internal FastSizeGenerator(CancellationToken cancellationToken) : this(
            path => Directory.Exists(path) && !UninstallToolsGlobalConfig.IsSystemDirectory(path),
            new Lazy<Func<string, FileSize?>>(() => new SizeProviders(cancellationToken).GetSize))
        {
        }

        internal FastSizeGenerator(Func<string, bool> canMeasure, Lazy<Func<string, FileSize?>> sizeProvider)
        {
            _canMeasure = canMeasure ?? throw new ArgumentNullException(nameof(canMeasure));
            _sizeProvider = sizeProvider ?? throw new ArgumentNullException(nameof(sizeProvider));
        }

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (!_canMeasure(target.InstallLocation)) return;

            var size = _sizeProvider.Value(target.InstallLocation);
            if (size.HasValue)
                target.EstimatedSize = size.Value;
        }

        private sealed class SizeProviders
        {
            private readonly FileSystemObjectClass _fileSystemObject;
            private volatile bool _everythingAvailable;

            private readonly CancellationToken _cancellationToken;

            public SizeProviders(CancellationToken cancellationToken)
            {
                _cancellationToken = cancellationToken;
                try
                {
                    _fileSystemObject = new FileSystemObjectClass();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Trace.WriteLine(@"FastSizeGenerator: Scripting.FileSystemObjectClass is not available - " + ex.Message);
                }

                try
                {
                    if (EvGetSize(UninstallToolsGlobalConfig.AssemblyLocation, cancellationToken).GetKbSize() == 0)
                        throw new SystemException("Test failed to get valid BCU directory size");

                    _everythingAvailable = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _everythingAvailable = false;
                    Trace.WriteLine(@"FastSizeGenerator: Everything search engine is not available - " + ex.Message);
                }
            }

            public FileSize? GetSize(string path)
            {
                if (_everythingAvailable)
                {
                    try
                    {
                        return EvGetSize(path, _cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Trace.WriteLine(ex);
                        _everythingAvailable = false;
                    }
                }

                if (_fileSystemObject != null)
                {
                    try
                    {
                        var folder = _fileSystemObject.GetFolder(path);
                        return new FileSize(Convert.ToInt64(folder.Size) / 1024);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Trace.WriteLine(ex);
                    }
                }

                return null;
            }
        }

        private static FileSize EvGetSize(string path, CancellationToken cancellationToken)
        {
            path = Path.GetFullPath(path);
            var esPath = Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, "es.exe");
            if (!File.Exists(esPath)) throw new FileNotFoundException();
            var args = $"-size -a-d -size-leading-zero -no-digit-grouping -size-format 1 path:\"{path}\"";
            var output = DiscoveryQuery.Read(new ProcessStartInfo(esPath, args), Encoding.UTF8, cancellationToken, timeoutSeconds: 40);
            var allResults = output.SplitNewlines(StringSplitOptions.RemoveEmptyEntries);

            long sum = 0;
            foreach (var result in allResults)
            {
                var split = result.Split(new[] { ' ' }, 2, StringSplitOptions.None);
                sum += long.Parse(split[0]);
            }
            return FileSize.FromBytes(sum);
        }

        public string[] RequiredValueNames { get; } = { nameof(ApplicationUninstallerEntry.InstallLocation) };
        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;
        public string[] CanProduceValueNames { get; } = { nameof(ApplicationUninstallerEntry.EstimatedSize) };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunLast;
    }
}
