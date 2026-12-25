namespace UninstallTools
{
    public enum UninstallerType
    {
        Unknown = 0,
        Msiexec,
        InnoSetup,
        Steam,
        Nsis,
        InstallShield,
        SdbInst,
        WindowsFeature,
        StoreApp = 9,
        SimpleDelete,
        Chocolatey,
        Oculus,
        PowerShell
    }
}