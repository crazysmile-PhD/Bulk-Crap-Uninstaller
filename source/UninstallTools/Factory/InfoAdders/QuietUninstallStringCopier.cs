namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class QuietUninstallStringCopier : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            target.UninstallString = target.QuietUninstallString;
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            !entry.UninstallPossible && !string.IsNullOrEmpty(entry.QuietUninstallString);
    }
}
