using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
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

    // Make a directory listing impossible during discovery and review. Windows
    // still needs normal access for the actual move to the Recycle Bin.
    private static void CheckRegisteredFolder(DirectoryInfo target, DirectoryInfo sibling)
    {
        var name = "BCU-" + Guid.NewGuid().ToString("N");
        var app = new ApplicationUninstallerEntry
        {
            IsRegistered = true, DisplayName = name, InstallLocation = target.FullName,
            RegistryPath = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name
        };
        var other = new ApplicationUninstallerEntry { DisplayName = "Other", InstallLocation = sibling.FullName };
        var inventory = new InventorySnapshot([other], true);
        const int count = 100;
        for (var i = 0; i < count; i++) File.WriteAllText(Path.Combine(target.FullName, $"{i}.exe"), "fixture");
        using var current = WindowsIdentity.GetCurrent();
        var denyListing = new FileSystemAccessRule(current.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var permissions = target.GetAccessControl(AccessControlSections.Access);
        permissions.AddAccessRule(denyListing);
        target.SetAccessControl(permissions);
        CleanupReview review;
        FileSystemJunk folder;
        try
        {
            try
            {
                _ = Directory.EnumerateFileSystemEntries(target.FullName).First();
                throw new InvalidDataException("Expected listing the synthetic installation to be denied.");
            }
            catch (UnauthorizedAccessException) { }

            new InfoAdderManager(false).AddMissingInformation(app);
            review = new CleanupReview(inventory, report => JunkManager.FindJunk([app], [other], _ => { }, [], report));
            if (review.Warnings.Count != 0) throw new AggregateException(review.Warnings);
            if (app.SortedExecutables != null || review.Candidates is not [FileSystemJunk root] ||
                root.Path is not DirectoryInfo || !string.Equals(root.Path.FullName, target.FullName, StringComparison.Ordinal) ||
                !review.TryBeginRemoval(inventory, [root], () => { }) || review.Actions.Count != 1 || review.Actions[0] != root)
                throw new InvalidDataException("Expected one whole-folder action with no executable index.");
            folder = root;
            Console.WriteLine($"Reviewed {count} executable markers as {review.Actions.Count} folder while directory listing was denied.");
        }
        finally
        {
            permissions.RemoveAccessRuleSpecific(denyListing);
            target.SetAccessControl(permissions);
        }

        Console.WriteLine($"Interactive Windows session: {Environment.UserInteractive}");
        try { review.Process(folder); }
        catch (InvalidOperationException) when (!Environment.UserInteractive && Directory.Exists(target.FullName))
        {
            Console.WriteLine($"Windows service session refused deletion of {name} without a desktop.");
            return;
        }
        if (Directory.Exists(target.FullName)) throw new InvalidDataException("The fixture was not removed.");
        Console.WriteLine($"Windows completed the whole-folder removal of {name}.");
    }

    // Run separately on a disposable runner with permission to create directory links.
    internal static int VerifyLinkBoundary()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;

        var root = Directory.CreateTempSubdirectory("bcu-link-");
        var target = root.CreateSubdirectory("BCU-" + Guid.NewGuid().ToString("N"));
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
            CheckRegisteredFolder(target, outside);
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
