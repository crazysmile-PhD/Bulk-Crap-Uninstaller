/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BulkCrapUninstaller.Functions.Tools
{
    internal static class StartupArgumentTools
    {
        internal static string? GetStartupUninstallListPath(IEnumerable<string>? commandLineArgs)
        {
            var candidate = commandLineArgs?.Skip(1).FirstOrDefault();
            return candidate != null && candidate.EndsWith(".bcul", StringComparison.OrdinalIgnoreCase)
                && File.Exists(candidate) ? candidate : null;
        }
    }
}
