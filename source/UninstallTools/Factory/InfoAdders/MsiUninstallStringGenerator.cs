using UninstallTools.Uninstaller;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class MsiUninstallStringGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (!target.CanGenerateMsiCommand)
                return;

            target.GenerateCommands(
                string.IsNullOrWhiteSpace(target.UninstallString)
                    ? UninstallManager.GetMsiString(target.BundleProviderKey, MsiUninstallModes.Uninstall) : null,
                string.IsNullOrEmpty(target.QuietUninstallString)
                    ? UninstallManager.GetMsiString(target.BundleProviderKey, MsiUninstallModes.QuietUninstall) : null);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.Normal;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.CanGenerateMsiCommand &&
            (!entry.UninstallPossible || string.IsNullOrEmpty(entry.QuietUninstallString));
    }
}
