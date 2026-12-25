/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable annotations
using System;
using System.IO;
using System.Linq;
using System.Text;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Resources;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal static class ListViewDelegates
    {
        internal static string AspectToStringConverter(object? x)
        {
            return x is long l ? new FileSize(l).ToString() : string.Empty;
        }

        internal static string BoolToYesNoAspectConverter(object? rowObject)
        {
            var result = rowObject as bool?;
            return result.ToYesNo();
        }

        internal static object ColumnGuidAspectGetter(object rowObj)
        {
            if (rowObj is ApplicationUninstallerEntry entry)
            {
                var result = entry.BundleProviderKey;
                if (!result.IsEmpty())
                    return $"{result:B}".ToUpperInvariant();
            }
            return string.Empty;
        }

        internal static object ColumnGuidGroupKeyGetter(object rowObj)
        {
            if (rowObj is ApplicationUninstallerEntry entry)
            {
                var result = entry.BundleProviderKey;
                if (result.Equals(Guid.Empty))
                    return Localisable.GuidFound;
            }
            return Localisable.GuidMissing;
        }

        internal static object ColumnInstallLocationGroupKeyGetter(object rowObj)
        {
            var entry = rowObj as ApplicationUninstallerEntry;
            return GetFuzzyDirectory(entry?.InstallLocation);
        }

        internal static object ColumnInstallSourceGroupKeyGetter(object rowObj)
        {
            var entry = rowObj as ApplicationUninstallerEntry;
            return GetFuzzyDirectory(entry?.InstallSource);
        }

        internal static object ColumnPublisherGroupKeyGetter(object rowObj)
        {
            var entry = rowObj as ApplicationUninstallerEntry;
            return string.IsNullOrEmpty(entry?.PublisherTrimmed) ? CommonStrings.Unknown : entry.PublisherTrimmed;
        }

        internal static object ColumnQuietUninstallStringGroupKeyGetter(object rowObj)
        {
            var entry = rowObj as ApplicationUninstallerEntry;
            return GetFuzzyDirectory(entry?.QuietUninstallString);
        }

        internal static object ColumnSizeAspectGetter(object x)
        {
            if (x is ApplicationUninstallerEntry applicationUninstallerEntry)
                return applicationUninstallerEntry.EstimatedSize.GetKbSize();
            return (long)0;
        }

        internal static object ColumnUninstallStringGroupKeyGetter(object rowObj)
        {
            var entry = rowObj as ApplicationUninstallerEntry;
            return GetFuzzyDirectory(entry?.UninstallString);
        }


        internal static string GetFirstCharGroupKeyGetter(ApplicationUninstallerEntry entry)
        {
            var name = entry.DisplayName.AsSpan().TrimStart();
            if (name.IsEmpty) return Localisable.Empty;
            if (char.IsAscii(name[0])) return AsciiGroups[name[0]];
            var runes = name.EnumerateRunes();
            if (!runes.MoveNext()) return Localisable.Empty;
            var rune = runes.Current;
            var first = Rune.ToUpperInvariant(rune).ToString();
            if (!Rune.IsLetter(rune)) return first;
            var decomposed = first.Normalize(NormalizationForm.FormD);
            return char.IsAsciiLetter(decomposed[0]) ? AsciiGroups[decomposed[0]] : first;
        }

        private static readonly string[] AsciiGroups = Enumerable.Range(0, 128)
            .Select(static i => char.ToUpperInvariant((char)i).ToString()).ToArray();

        internal static object DisplayVersionGroupKeyGetter(object rowObject)
        {
            var entry = rowObject as ApplicationUninstallerEntry;
            if (string.IsNullOrEmpty(entry?.DisplayVersion))
                return CommonStrings.Unknown;

            var dotIndex = entry.DisplayVersion.IndexOf('.', StringComparison.Ordinal);
            return dotIndex > 0 ? string.Concat(entry.DisplayVersion.AsSpan(0, dotIndex), ".x") : entry.DisplayVersion;
        }

        internal static object ColumnSizeGroupKeyGetter(object rowObject)
        {
            return rowObject is not ApplicationUninstallerEntry entry ? 0L : entry.EstimatedSize.UnitKilobytes;
        }




        private static string GetFuzzyDirectory(string? fullCommand)
        {
            if (string.IsNullOrWhiteSpace(fullCommand)) return Localisable.Empty;
            var file = ProcessStartCommand.TryParse(fullCommand, out var command) ? command.FileName : fullCommand;
            if (Path.GetFileNameWithoutExtension(file).Equals("msiexec", StringComparison.OrdinalIgnoreCase)) return "MsiExec";
            if (!Path.IsPathFullyQualified(file) || Path.GetDirectoryName(file) is not { } parent) return Localisable.Empty;
            var root = Path.GetPathRoot(parent);
            if (root == null) return Localisable.Empty;
            var end = parent.AsSpan(root.Length).IndexOfAny('\\', '/');
            return end < 0 ? Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar
                : parent[..(root.Length + end + 1)];
        }

        private static readonly string UninstallStringTrimString = '"' + Program.AssemblyLocation.FullName + '\\';

        private static string CleanupUninstallString(string? uninstallString)
        {
            if (uninstallString == null)
                return string.Empty;

            if (uninstallString.StartsWith(UninstallStringTrimString, StringComparison.OrdinalIgnoreCase))
            {
                var trimmed = uninstallString.Substring(UninstallStringTrimString.Length);
                var closingQuote = trimmed.IndexOf('"', StringComparison.Ordinal);
                if (closingQuote >= 0)
                {
                    trimmed = trimmed.Remove(closingQuote, 1);
                    return trimmed;
                }
            }
            return uninstallString;
        }

        public static object ColumnUninstallStringGetter(object rowobject)
        {
            if (rowobject is ApplicationUninstallerEntry entry)
                return CleanupUninstallString(entry.UninstallString);
            return string.Empty;
        }

        public static object ColumnQuietUninstallStringGetter(object rowobject)
        {
            if (rowobject is ApplicationUninstallerEntry entry)
                return CleanupUninstallString(entry.QuietUninstallString);
            return string.Empty;
        }
    }
}