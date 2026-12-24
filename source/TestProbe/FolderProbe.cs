using System;
using System.IO;
using Klocman;

namespace BulkCrapUninstallerTests;

internal static class FolderProbe
{
    private static void ExpectBlocked(string path)
    {
        try { FolderRemoval.Review(path); }
        catch (IOException) { return; }
        throw new InvalidDataException("Folder review allowed a link.");
    }

    // Run separately on a disposable runner with permission to create directory links.
    internal static int VerifyLinkBoundary()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;

        var root = Directory.CreateTempSubdirectory("bcu-link-");
        var target = root.CreateSubdirectory("target");
        var outside = root.CreateSubdirectory("outside");
        var link = Path.Combine(target.FullName, "link");
        var marker = Path.Combine(outside.FullName, "keep.txt");
        try
        {
            File.WriteAllText(marker, "keep");
            File.WriteAllText(Path.Combine(target.FullName, "test.txt"), "test");
            Directory.CreateSymbolicLink(link, outside.FullName);
            var sizes = new DirectorySizeCache(default);
            if (sizes.GetBytes(target.FullName) != 4 || sizes.GetBytes(link) != null)
                throw new InvalidDataException("The size calculation followed a link.");
            ExpectBlocked(target.FullName);
            ExpectBlocked(link);
            if (File.ReadAllText(marker) != "keep")
                throw new InvalidDataException("The linked file was modified.");
            return 0;
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            root.Delete(true);
        }
    }
}
