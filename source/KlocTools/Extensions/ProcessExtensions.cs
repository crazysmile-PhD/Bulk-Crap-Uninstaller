using System;
using System.Diagnostics;
using Klocman.Tools;

namespace Klocman.Extensions;

internal static class ProcessExtensions
{
    internal static int StartAndWait(this ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        using var launcher = Process.Start(startInfo);
        if (launcher == null) return -1;
        launcher.WaitForExit();
        var children = ProcessSnapshot.Capture().ChildrenOf(launcher);
        foreach (var child in children)
        {
            using (child) child.WaitForExit();
        }
        return launcher.ExitCode;
    }
}
