/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Native;

namespace UninstallTools.Factory.InfoAdders
{
    public class MsiInfoAdder : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {

            if (target.UninstallerKind != UninstallerType.Msiexec)
                return;

            ApplyMsiInfo(target, target.BundleProviderKey);
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerKind),
            nameof(ApplicationUninstallerEntry.BundleProviderKey)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;
        public string[] CanProduceValueNames { get; } =  {
            nameof(ApplicationUninstallerEntry.RawDisplayName),
            nameof(ApplicationUninstallerEntry.DisplayVersion),
            nameof(ApplicationUninstallerEntry.Publisher),
            nameof(ApplicationUninstallerEntry.InstallLocation),
            nameof(ApplicationUninstallerEntry.InstallSource),
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.DisplayIcon),
            nameof(ApplicationUninstallerEntry.AboutUrl),
            nameof(ApplicationUninstallerEntry.InstallDate),

        };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunFirst;




        private static void ApplyMsiInfo(ApplicationUninstallerEntry entry, Guid guid)
        {

            if (!MsiTools.IsInstalled(guid))
                return;

            FillInMissingInfoMsiHelper(() => entry.RawDisplayName, x => entry.RawDisplayName = x, guid,
                MsiWrapper.INSTALLPROPERTY.INSTALLEDPRODUCTNAME, MsiWrapper.INSTALLPROPERTY.PRODUCTNAME);

            FillInMissingInfoMsiHelper(() => entry.DisplayVersion, x => entry.DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(x), guid,
                MsiWrapper.INSTALLPROPERTY.VERSIONSTRING, MsiWrapper.INSTALLPROPERTY.VERSION);

            FillInMissingInfoMsiHelper(() => entry.Publisher, x => entry.Publisher = x, guid,
                MsiWrapper.INSTALLPROPERTY.PUBLISHER);

            FillInMissingInfoMsiHelper(() => entry.InstallLocation, x => entry.InstallLocation = x, guid,
                MsiWrapper.INSTALLPROPERTY.INSTALLLOCATION);

            FillInMissingInfoMsiHelper(() => entry.InstallSource, x => entry.InstallSource = x, guid,
                MsiWrapper.INSTALLPROPERTY.INSTALLSOURCE);

            FillInMissingInfoMsiHelper(() => entry.UninstallerFullFilename, x => entry.UninstallerFullFilename = x, guid,
                MsiWrapper.INSTALLPROPERTY.LOCALPACKAGE);

            FillInMissingInfoMsiHelper(() => entry.DisplayIcon, x => entry.DisplayIcon = x, guid,
                MsiWrapper.INSTALLPROPERTY.PRODUCTICON);

            FillInMissingInfoMsiHelper(() => entry.AboutUrl, x => entry.AboutUrl = x, guid,
                MsiWrapper.INSTALLPROPERTY.HELPLINK, MsiWrapper.INSTALLPROPERTY.URLUPDATEINFO,
                MsiWrapper.INSTALLPROPERTY.URLINFOABOUT);

            if (entry.InstallDate.IsDefault())
            {
                var temp = MsiTools.MsiGetProductInfo(guid, MsiWrapper.INSTALLPROPERTY.INSTALLDATE);
                if (temp.IsNotEmpty())
                {
                    try
                    {
                        entry.InstallDate = new DateTime(int.Parse(temp.Substring(0, 4)),
                                                         int.Parse(temp.Substring(4, 2)),
                                                         int.Parse(temp.Substring(6, 2)));
                    }
                    catch
                    {

                    }
                }
            }


            if (string.IsNullOrWhiteSpace(entry.InstallLocation) || entry.SortedExecutables == null)
            {
                var paths = MsiTools.GetInstalledComponentPaths(guid);
                if (paths == null) return;


                var executables = paths.Filenames.Where(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (executables.Length > 0)
                {
                    var addedInstallLocation = false;
                    if (string.IsNullOrWhiteSpace(entry.InstallLocation))
                    {
                        var bestGuess = executables.GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
                                                   .Where(x => !UninstallToolsGlobalConfig.IsSystemDirectory(x.Key))
                                                   .OrderByDescending(x => UninstallToolsGlobalConfig.IsPathInsideProgramFiles(x.Key))
                                                   .ThenBy(x => x.Key.Length)
                                                   .FirstOrDefault();

                        if (!string.IsNullOrEmpty(bestGuess?.Key))
                        {
                            entry.InstallLocation = bestGuess.Key;
                            addedInstallLocation = true;
                        }
                    }


                    var executablesToSort = executables.Select(x => new FileInfo(x));

                    if (entry.SortedExecutables != null) executablesToSort = executablesToSort.Concat(entry.SortedExecutables.Select(x => new FileInfo(x)));

                    if (addedInstallLocation) executablesToSort = executablesToSort.Concat(AppExecutablesSearcher.ScanDirectory(new DirectoryInfo(entry.InstallLocation)).ExecutableFiles);
                    
                    entry.SortedExecutables = AppExecutablesSearcher.SortListExecutables(executablesToSort.DistinctBy(x => x.FullName, StringComparer.OrdinalIgnoreCase), entry.DisplayName)
                                                                    .Select(x => x.FullName).ToArray();
                }


                if (string.IsNullOrWhiteSpace(entry.InstallLocation))
                {
                    var bestGuess = paths.Filenames
                                         .Where(Path.HasExtension)
                                         .GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
                                         .Where(x => !UninstallToolsGlobalConfig.IsSystemDirectory(x.Key))
                                         .OrderByDescending(x => UninstallToolsGlobalConfig.IsPathInsideProgramFiles(x.Key))
                                         .ThenByDescending(x => x.Count())
                                         .ThenBy(x => x.Key.Length)
                                         .FirstOrDefault();

                    if (!string.IsNullOrEmpty(bestGuess?.Key))
                        entry.InstallLocation = bestGuess.Key;
                }
            }
        }

        private static void FillInMissingInfoMsiHelper(Func<string> get, Action<string> set, Guid guid,
            params MsiWrapper.INSTALLPROPERTY[] properties)
        {
            if (string.IsNullOrEmpty(get()))
            {
                foreach (var item in properties)
                {
                    var temp = MsiTools.MsiGetProductInfo(guid, item);


                    if (temp.IsNotEmpty())
                        set(temp);
                }
            }
        }
    }
}