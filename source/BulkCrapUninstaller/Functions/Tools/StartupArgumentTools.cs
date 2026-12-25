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
