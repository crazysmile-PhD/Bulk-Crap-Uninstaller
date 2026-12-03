/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Collections.Generic;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk
{
    /// <summary>The source category shown for a leftover result.</summary>
    public interface IJunkSource
    {
        string CategoryName { get; }
    }

    /// <summary>A scanner that finds leftovers belonging to an application.</summary>
    public interface IJunkCreator : IJunkSource
    {
        void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers);
        IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target);
    }
}