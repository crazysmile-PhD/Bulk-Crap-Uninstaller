/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory
{
#nullable enable

    public interface IApplicationInfoCache
    {
        ApplicationUninstallerEntry? TryGetCachedItem(ApplicationUninstallerEntry? entry);
        void TryCacheItem(ApplicationUninstallerEntry? entry);
        void Save();
    }
#nullable restore
}
