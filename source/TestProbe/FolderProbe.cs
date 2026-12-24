using System;
using System.IO;
using Klocman;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

internal static class FolderProbe
{
    private static void ExpectBlocked(string path)
    {
        try { FolderRemoval.Review(path); }
        catch (IOException) { return; }
        throw new InvalidDataException("Folder review allowed a link.");
    }

    private static void CheckScoopVersionLink(DirectoryInfo root, DirectoryInfo outside)
    {
        var app = root.CreateSubdirectory("app");
        var version = app.CreateSubdirectory("1.0");
        var record = Path.Combine(version.FullName, "install.json");
        var current = Path.Combine(app.FullName, "current");
        File.WriteAllText(record, "{}");
        Directory.CreateSymbolicLink(current, version.FullName);
        try
        {
            if (!string.Equals(ScoopFactory.InstallRecord(app), record, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The local Scoop version was not recognized.");
        }
        finally { Directory.Delete(current); }

        Directory.CreateSymbolicLink(current, outside.FullName);
        try
        {
            try { ScoopFactory.InstallRecord(app); }
            catch (IOException) { return; }
            throw new InvalidDataException("Scoop followed an unrelated installation.");
        }
        finally { Directory.Delete(current); }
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
            var binary = Path.Combine(target.FullName, "bin");
            File.WriteAllText(Path.Combine(outside.FullName, "outside.exe"), "fixture");
            Directory.CreateSymbolicLink(binary, outside.FullName);
            try
            {
                if (DirectoryFactory.ScanDirectory(target, []).Count != 0 ||
                    DirectoryFactory.ScanDirectory(new DirectoryInfo(binary), []).Count != 0)
                    throw new InvalidDataException("Directory discovery followed an external executable link.");
            }
            finally { Directory.Delete(binary); }
            CheckScoopVersionLink(root, outside);
            ShortcutProbe.Verify(root);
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
