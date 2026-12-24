/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk
{

    public interface IJunkSource
    {
        string CategoryName { get; }
    }


    internal interface IReportingJunkCreator : IJunkCreator
    {
        void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers, Action<Exception> reportError,
            Action<string> reportProgress);
    }

    public interface IJunkCreator : IJunkSource
    {
        void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers);
        IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target);
    }
}