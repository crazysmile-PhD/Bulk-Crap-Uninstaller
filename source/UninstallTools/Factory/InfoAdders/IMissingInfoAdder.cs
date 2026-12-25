/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders;

internal interface IMissingInfoAdder
{
    InfoAdderPriority Priority { get; }

    // May be evaluated again after another rule fills a missing field. Keep it free of side effects and I/O.
    bool CanRun(ApplicationUninstallerEntry entry);

    void AddMissingInformation(ApplicationUninstallerEntry target);
}
