/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Linq;

using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    public class FileIconGetter : IMissingInfoAdder
    {
        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.SortedExecutables)
        };

        public bool RequiresAllValues { get; } = false;
        public bool AlwaysRun { get; } = false;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.DisplayIcon),
            nameof(ApplicationUninstallerEntry.IconBitmap)
        };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunLast;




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