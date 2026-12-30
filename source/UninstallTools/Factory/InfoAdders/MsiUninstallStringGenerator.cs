using UninstallTools.Uninstaller;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class MsiUninstallStringGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (!target.CanGenerateMsiCommand)
                return;

            if (string.IsNullOrWhiteSpace(target.UninstallString))
                target.UninstallString = UninstallManager.GetMsiString(target.BundleProviderKey,
                    MsiUninstallModes.Uninstall);

            if (string.IsNullOrEmpty(target.QuietUninstallString))
                target.QuietUninstallString = UninstallManager.GetMsiString(target.BundleProviderKey,
                    MsiUninstallModes.QuietUninstall);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.Normal;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.CanGenerateMsiCommand &&
            (!entry.UninstallPossible || string.IsNullOrEmpty(entry.QuietUninstallString));
    }
}
