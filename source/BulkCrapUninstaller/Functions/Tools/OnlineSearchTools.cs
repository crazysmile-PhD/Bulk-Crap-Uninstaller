/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.ComponentModel;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.Tools
{
    internal static class OnlineSearchTools
    {
        public static void SearchGoogle(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://www.google.com/search?q=", GetFullName);
        }
        public static void SearchFilehippo(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://filehippo.com/search?q=", GetTrimmedName);
        }
        public static void SearchSourceforge(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://sourceforge.net/directory/?q=", GetTrimmedName);
        }

        public static void SearchFosshub(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://www.fosshub.com/search/", GetTrimmedName);
        }

        public static void SearchAlternativeTo(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://alternativeto.net/browse/search/?q=", GetTrimmedName);
        }

        public static void SearchGithub(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://github.com/search?q=", GetTrimmedName);
        }

        public static void SearchSlantCo(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            SearchOnline(selectedUninstallers, @"https://www.slant.co/search?query=", GetTrimmedName);
        }

        private static string GetTrimmedName(ApplicationUninstallerEntry entry)
        {
            var displayNameTrimmed = entry.DisplayNameTrimmed;
            return displayNameTrimmed.Length > 3 ? displayNameTrimmed : entry.DisplayName;
        }

        private static string GetFullName(ApplicationUninstallerEntry entry)
        {
            return entry.DisplayName;
        }

        private static void SearchOnline(IEnumerable<ApplicationUninstallerEntry> entries, string prefix,
            Func<ApplicationUninstallerEntry, string> getName)
        {
            var names = entries.Select(getName).Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.Ordinal).ToList();
            if (MessageBoxes.SearchOnlineMessageBox(names.Count) != MessageBoxes.PressedButton.Yes) return;
            try
            {
                foreach (var name in names)
                    Process.Start(new ProcessStartInfo(prefix + Uri.EscapeDataString(name)) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                MessageBoxes.SearchOnlineError(error);
            }
        }
    }
}
