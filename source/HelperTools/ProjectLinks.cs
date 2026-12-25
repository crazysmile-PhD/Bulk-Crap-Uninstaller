using System;

namespace Klocman;

internal static class ProjectLinks
{
    internal const string Repository = "https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller";
    internal static Uri LatestRelease { get; } = new(Repository + "/releases/latest");
}
