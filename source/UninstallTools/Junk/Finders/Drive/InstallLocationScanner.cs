/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Collections.Generic;
using System.Linq;
using UninstallTools.Junk.Confidence;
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
            if (!target.IsInstallLocationValid(_programFileRoots)) yield break;

            var resultNode = GetJunkNodeFromLocation(GetOtherInstallLocations(target), target.InstallLocation, target);
            if (resultNode != null)
            {
                if (target.UninstallerKind == UninstallerType.StoreApp)
                    resultNode.Confidence.Add(ConfidenceRecords.IsStoreApp);
                yield return resultNode;
            }
        }

        public override string CategoryName => Localisation.Junk_Drive_GroupName;
    }
}