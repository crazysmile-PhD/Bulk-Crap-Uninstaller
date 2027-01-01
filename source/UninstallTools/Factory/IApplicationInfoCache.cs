using System.Collections.Generic;
using System.Threading;

namespace UninstallTools.Factory;

public interface IApplicationInfoCache
{
    bool TryApply(ApplicationUninstallerEntry entry);
    void Save(IEnumerable<ApplicationUninstallerEntry> inventory);

    void Save(IEnumerable<ApplicationUninstallerEntry> inventory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Save(inventory);
    }
}
