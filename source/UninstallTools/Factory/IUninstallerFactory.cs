using System.Collections.Generic;
using System.Threading;

namespace UninstallTools.Factory
{
    public interface IIndependantUninstallerFactory : IUninstallerFactory
    {
        string DisplayName { get; }

        IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
            CancellationToken cancellationToken) => GetUninstallerEntries(progressCallback);
    }

    public interface IUninstallerFactory
    {

        IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback);
    }
}