namespace UninstallTools.Factory.InfoAdders;

internal interface IMissingInfoAdder
{
    InfoAdderPriority Priority { get; }

    bool CanRun(ApplicationUninstallerEntry entry);

    void AddMissingInformation(ApplicationUninstallerEntry target);
}
