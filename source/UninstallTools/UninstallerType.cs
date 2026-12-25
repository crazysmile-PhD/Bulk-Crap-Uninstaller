/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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
        // Value 8 belonged to the retired update provider. Keep all later IDs stable.
        StoreApp = 9,
        SimpleDelete,
        Chocolatey,
        Oculus,
        PowerShell
    }
}