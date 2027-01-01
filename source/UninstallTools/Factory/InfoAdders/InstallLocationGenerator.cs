namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class InstallLocationGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (CanRun(target)) target.InferInstallLocation(target.UninstallerLocation, fromCommand: true);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind is UninstallerType.Nsis or UninstallerType.InnoSetup &&
            string.IsNullOrEmpty(entry.InstallLocation) && !string.IsNullOrEmpty(entry.UninstallerLocation);
    }
}
