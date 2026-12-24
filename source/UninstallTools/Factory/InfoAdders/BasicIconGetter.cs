/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.IO;
using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class BasicIconGetter : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry entry)
        {
            if (entry.IconBitmap != null || string.IsNullOrEmpty(entry.DisplayIcon) ||
                ApplicationEntryTools.PathPointsToMsiExec(entry.DisplayIcon)) return;
            var path = File.Exists(entry.DisplayIcon) ? entry.DisplayIcon : ApplicationEntryTools.ExtractFullFilename(entry.DisplayIcon);
            if (DrawingTools.TryExtractAssociatedIcon(path) is not { } icon) return;
            entry.DisplayIcon = path;
            entry.IconBitmap = icon;
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.IconBitmap == null && !string.IsNullOrEmpty(entry.DisplayIcon);
    }
}
