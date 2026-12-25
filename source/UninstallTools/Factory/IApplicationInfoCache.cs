using System.Collections.Generic;

namespace UninstallTools.Factory;

public interface IApplicationInfoCache
{
    bool TryApply(ApplicationUninstallerEntry entry);
    void Save(IEnumerable<ApplicationUninstallerEntry> inventory);
}
