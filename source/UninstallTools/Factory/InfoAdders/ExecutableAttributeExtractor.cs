/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class ExecutableAttributeExtractor : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.SortedExecutables is not { Length: > 0 })
                return;

            FillInformationFromFileAttribs(target, target.SortedExecutables[0], true);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.SortedExecutables is { Length: > 0 } &&
            (string.IsNullOrEmpty(entry.RawDisplayName) || string.IsNullOrEmpty(entry.DisplayVersion) ||
             string.IsNullOrEmpty(entry.Publisher));

        internal static void FillInformationFromFileAttribs(ApplicationUninstallerEntry targetEntry, string infoSourceFilename, bool onlyUnpopulated)
        {
            FileVersionInfo verInfo;
            try
            {
                verInfo = FileVersionInfo.GetVersionInfo(infoSourceFilename);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex))
            {
                return;
            }

            bool CanFill(string? value) => !onlyUnpopulated || string.IsNullOrWhiteSpace(value);

            var companyName = verInfo.CompanyName?.Trim();
            if (CanFill(targetEntry.Publisher) && !string.IsNullOrEmpty(companyName))
                targetEntry.Publisher = companyName;

            if (CanFill(targetEntry.RawDisplayName))
            {
                var fileDescription = StringTools.StripStringFromVersionNumber(verInfo.FileDescription?.Trim());
                var productName = verInfo.ProductName?.Trim();
                if (!string.IsNullOrEmpty(fileDescription))
                {
                    if (!string.IsNullOrEmpty(productName) && productName.Length > fileDescription.Length)
                        targetEntry.RawDisplayName = productName;
                    else
                        targetEntry.RawDisplayName = fileDescription;
                }
                else if (!string.IsNullOrEmpty(productName))
                    targetEntry.RawDisplayName = productName;
            }

            var comment = verInfo.Comments?.Trim();
            if (CanFill(targetEntry.Comment) && !string.IsNullOrEmpty(comment))
                targetEntry.Comment = comment;

            if (CanFill(targetEntry.DisplayVersion))
            {
                var productVersion = verInfo.ProductVersion?.Trim();
                if (string.IsNullOrEmpty(productVersion))
                    productVersion = verInfo.FileVersion?.Trim();

                if (!string.IsNullOrEmpty(productVersion))
                    targetEntry.DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(productVersion);
            }
        }
    }
}
