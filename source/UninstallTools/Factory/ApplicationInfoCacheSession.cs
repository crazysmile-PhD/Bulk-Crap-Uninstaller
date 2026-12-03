using System;
using System.Diagnostics;
using System.IO;

namespace UninstallTools.Factory
{
#nullable enable
    /// <summary>Owns an optional cache and retires snapshots when it is disabled.</summary>
    public sealed class ApplicationInfoCacheSession
    {
        private readonly object _sync = new();
        private ApplicationUninstallerFactoryCache? _cache;

        public ApplicationInfoCacheSession(string filename) => Filename = filename ?? throw new ArgumentNullException(nameof(filename));
        public string Filename { get; }

        public bool Enabled
        {
            get { lock (_sync) return _cache != null; }
            set
            {
                lock (_sync)
                {
                    if (value == (_cache != null)) return;
                    if (value) Reload();
                    else RetireCurrent();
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
                    if (wasEnabled) RetireCurrent();
                    else File.Delete(Filename);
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
            cache?.RetireAndDelete();
        }

        private void Reload()
        {
            try
            {
                var cache = new ApplicationUninstallerFactoryCache(Filename);
                if (File.Exists(Filename)) cache.Read();
                _cache = cache;
            }
            catch (SystemException ex)
            {
                _cache = new ApplicationUninstallerFactoryCache(Filename);
                Trace.WriteLine("Cache reload failed: " + ex);
            }
        }
    }
#nullable restore
}
