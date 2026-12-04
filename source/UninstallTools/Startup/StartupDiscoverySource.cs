using System;
using System.Collections.Generic;

namespace UninstallTools.Startup
{

    public sealed class StartupDiscoverySource
    {
        private readonly Func<Action<Exception>, IEnumerable<StartupEntryBase>> _getEntries;

        public StartupDiscoverySource(string name, Func<Action<Exception>, IEnumerable<StartupEntryBase>> getEntries)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            _getEntries = getEntries ?? throw new ArgumentNullException(nameof(getEntries));
        }

        public string Name { get; }
        public IEnumerable<StartupEntryBase> GetEntries(Action<Exception> reportError) =>
            _getEntries(reportError ?? throw new ArgumentNullException(nameof(reportError)));
    }
}
