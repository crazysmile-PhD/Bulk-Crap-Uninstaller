/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Linq;
using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class WebBrowserMarker : IMissingInfoAdder
    {
        private static readonly string[] BrowserExecutables = WindowsTools.GetInstalledWebBrowsers();

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target == null || target.SortedExecutables.Length == 0) return;

            target.IsWebBrowser = target.SortedExecutables.Any(
                x => BrowserExecutables.Any(
                    y => PathTools.PathsEqual(x, y)));
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            !entry.IsWebBrowser && entry.SortedExecutables is { Length: > 0 };
    }
}
