/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Collections.Generic;
using System.Linq;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Drive
{
    public class InstallLocationScanner : JunkCreatorBase
    {
        private readonly IReadOnlyCollection<string> _programFileRoots;

        public InstallLocationScanner(IReadOnlyCollection<string> programFileRoots)
        {
            _programFileRoots = programFileRoots?.ToArray() ?? throw new System.ArgumentNullException(nameof(programFileRoots));
        }

        public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            System.ArgumentNullException.ThrowIfNull(target);
            // An uninstaller can be hosted in a shared directory. Its parent
            // and matching filenames are never proof of a product installation.
            if (target.UninstallerKind is UninstallerType.StoreApp or UninstallerType.WindowsFeature ||
                target.ConfirmedInstallLocation == null || !target.IsInstallLocationValid(_programFileRoots)) yield break;

            var node = GetJunkNodeFromLocation(GetOtherInstallLocations(target), target.InstallLocation, target);
            if (node != null) yield return node;
        }

        public override string CategoryName => Localisation.Junk_Drive_GroupName;
    }
}