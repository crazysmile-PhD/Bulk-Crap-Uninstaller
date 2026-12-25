/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Collections.Generic;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

public sealed class UninstallerKeySearcher : JunkCreatorBase
{
    public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        System.ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(target.RegistryPath)) yield break;
        var item = new RegistryKeyJunk(target.RegistryPath, target, this);
        if (!RegistryRemoval.IsRegistration(item.FullRegKeyPath) || !RegistryRemoval.Allows(item) || !item.RegKeyExists())
            yield break;
        item.Confidence.Add(ConfidenceRecords.IsUninstallerRegistryKey);
        yield return item;
    }

    public override string CategoryName => Localisation.Junk_UninstallerKey_GroupName;
}
