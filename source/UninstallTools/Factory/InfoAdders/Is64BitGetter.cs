/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class Is64BitGetter : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.SortedExecutables == null || target.SortedExecutables.Length == 0 ||
                target.Is64Bit != MachineType.Unknown)
                return;

            try
            {
                target.Is64Bit = FilesystemTools.CheckExecutableMachineType(target.SortedExecutables[0]);
            }
            catch (Exception ex) when (ExternalFailure.Path(ex) || ex is BadImageFormatException)
            {
                target.Is64Bit = MachineType.Unknown;
            }
        }

        public InfoAdderPriority Priority => InfoAdderPriority.Normal;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.Is64Bit == MachineType.Unknown && entry.SortedExecutables is { Length: > 0 };
    }
}
