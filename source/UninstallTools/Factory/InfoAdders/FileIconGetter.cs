/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Linq;

using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class FileIconGetter : IMissingInfoAdder
    {
        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.IconBitmap == null && entry.UninstallerKind != UninstallerType.SdbInst &&
            (!string.IsNullOrEmpty(entry.UninstallerFullFilename) || entry.SortedExecutables is { Length: > 0 });

        public void AddMissingInformation(ApplicationUninstallerEntry entry)
        {
            if (entry.IconBitmap != null)
                return;

            if (entry.UninstallerKind == UninstallerType.SdbInst)
                return;

            if (entry.SortedExecutables != null)
            {
                foreach (var executablePath in entry.SortedExecutables.Take(2))
                {
                    var exeIcon = DrawingTools.TryExtractAssociatedIcon(executablePath);
                    if (exeIcon != null)
                    {
                        entry.DisplayIcon = executablePath;
                        entry.IconBitmap = exeIcon;
                        return;
                    }
                }
            }

            var uninsIcon = DrawingTools.TryExtractAssociatedIcon(entry.UninstallerFullFilename);
            if (uninsIcon != null)
            {
                entry.DisplayIcon = entry.UninstallerFullFilename;
                entry.IconBitmap = uninsIcon;
            }
        }
    }
}
