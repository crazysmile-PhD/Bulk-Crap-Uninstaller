/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Misc
{
    public sealed class StartupJunk : IJunkCreator
    {
        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
        }

        public string CategoryName => Localisation.Junk_Startup_GroupName;

        public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            return target.StartupEntries.Where(x => x.BelongsTo(target) && x.StillExists())
                .Select(x => (IJunkResult)new StartupJunkNode(x, target, this));
        }
    }
}