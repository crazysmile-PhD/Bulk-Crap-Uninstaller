/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Linq;
using System.Security;

using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class KnownNameIconGetter : IMissingInfoAdder
    {
        private static readonly string[] IconNames =
        {
            "DisplayIcon.ico", "Icon.ico", "app.ico", "appicon.ico",
            "application.ico", "logo.ico"
        };

        public InfoAdderPriority Priority => InfoAdderPriority.Normal;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.IconBitmap == null &&
            (!string.IsNullOrEmpty(entry.UninstallerLocation) || !string.IsNullOrEmpty(entry.InstallLocation));

        public void AddMissingInformation(ApplicationUninstallerEntry entry)
        {
            if (entry.IconBitmap != null)
                return;

            if (entry.UninstallerKind == UninstallerType.SdbInst)
                return;

            try
            {

                var query = from targetDir in new[] {entry.InstallLocation, entry.UninstallerLocation}
                    where !string.IsNullOrEmpty(targetDir) && Directory.Exists(targetDir)
                    from iconName in IconNames
                    let combinedIconPath = Path.Combine(targetDir, iconName)
                    where File.Exists(combinedIconPath)
                    select combinedIconPath;

                foreach (var iconPath in query)
                {
                    var icon = DrawingTools.TryExtractAssociatedIcon(iconPath);
                    if (icon != null)
                    {
                        entry.IconBitmap = icon;
                        entry.DisplayIcon = iconPath;
                        return;
                    }
                }
            }
            catch (SecurityException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
