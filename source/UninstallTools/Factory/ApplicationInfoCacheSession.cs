using Klocman;
using System;
using System.Diagnostics;
using System.IO;

namespace UninstallTools.Factory
{
#nullable enable

    public sealed class ApplicationInfoCacheSession
    {
        private readonly object _sync = new();
        private ApplicationUninstallerFactoryCache? _cache;
        private bool _deletePending;

        public ApplicationInfoCacheSession(string filename) => Filename = filename ?? throw new ArgumentNullException(nameof(filename));
        public string Filename { get; }

        public bool Enabled
        {
            get { lock (_sync) return _cache != null; }
            set
            {
                lock (_sync)
                {
                    if (!value)
                    {
                        if (_cache == null && _deletePending) return;
                        // Also clean up a file left behind by a previous disabled session.
                        RetireCurrent();
                        return;
                    }
                    if (_cache != null) return;
                    if (_deletePending) RetireCurrent();
                    Reload();
                }
            }
        }

        public IApplicationInfoCache? Capture()
        {
            lock (_sync) return _cache;
        }

        public void Clear()
        {
            lock (_sync)
            {
                var wasEnabled = _cache != null;
                try
                {
                    RetireCurrent();
                }
                finally
                {
                    if (wasEnabled) _cache = new ApplicationUninstallerFactoryCache(Filename);
                }
            }
        }

        private void RetireCurrent()
        {
            var cache = _cache;
            _cache = null;
            _deletePending = true;
            try
            {
                if (cache == null) File.Delete(Filename);
                else cache.RetireAndDelete();
            }
            catch (DirectoryNotFoundException) { }
            _deletePending = false;
        }

        private void Reload()
        {
            try
            {
                var cache = new ApplicationUninstallerFactoryCache(Filename);
                if (File.Exists(Filename)) cache.Read();
                _cache = cache;
            }
            catch (Exception ex) when (ExternalFailure.Path(ex))
            {
                _cache = new ApplicationUninstallerFactoryCache(Filename);
                Trace.WriteLine("Cache reload failed: " + ex);
            }
        }
    }
#nullable restore
}
