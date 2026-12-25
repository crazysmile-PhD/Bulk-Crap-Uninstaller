/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Uninstaller
{
    public enum UninstallStatus
    {
        Uninstalling,
        Waiting,
        Completed,
        Failed,
        Skipped,
        Protected,
        Invalid,
        Paused,
        Unconfirmed
    }
}