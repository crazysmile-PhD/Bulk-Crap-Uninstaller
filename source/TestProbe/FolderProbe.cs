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
        CleanupReview Review() => new(inventory, report =>
            JunkManager.FindJunk([app], [other], _ => { }, [], report), afterUninstall: true);
        const int count = 100;
        for (var i = 0; i < count; i++) File.WriteAllText(Path.Combine(target.FullName, $"{i}.exe"), "fixture");
        using var current = WindowsIdentity.GetCurrent();
        var denyListing = new FileSystemAccessRule(current.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var permissions = target.GetAccessControl(AccessControlSections.Access);
        permissions.AddAccessRule(denyListing);
        target.SetAccessControl(permissions);
        try
        {
            try
            {
                _ = Directory.EnumerateFileSystemEntries(target.FullName).First();
                throw new InvalidDataException("Expected listing the synthetic installation to be denied.");
            }
            catch (UnauthorizedAccessException) { }

            new InfoAdderManager(false).AddMissingInformation(app);
            var denied = Review();
            if (app.SortedExecutables != null || denied.Candidates.Count != 0 || denied.Warnings.Count != 0)
                throw new InvalidDataException("An inaccessible installation was not withheld.");
        }
        finally
        {
            permissions.RemoveAccessRuleSpecific(denyListing);
            target.SetAccessControl(permissions);
        }

        var review = Review();
        if (review.Warnings.Count != 0) throw new AggregateException(review.Warnings);
        if (review.Candidates is not [FileSystemJunk folder] || folder.Path is not DirectoryInfo ||
            !string.Equals(folder.Path.FullName, target.FullName, StringComparison.Ordinal) ||
            !review.TryBeginRemoval(inventory, [folder], () => { }) || review.Actions.Count != 1)
            throw new InvalidDataException("Expected one reviewed installation folder.");

        var injected = Path.Combine(target.FullName, "late-link");
        var modified = Directory.GetLastWriteTimeUtc(target.FullName);
        Directory.CreateSymbolicLink(injected, sibling.FullName);
        try
        {
            Directory.SetLastWriteTimeUtc(target.FullName, modified);
            if (Review().Candidates.Count != 0) throw new InvalidDataException("A linked folder was offered for cleanup.");
            try
            {
                review.Process(folder);
                throw new InvalidOperationException("A link added after approval was not detected.");
            }
            catch (IOException) { }
        }
        finally { Directory.Delete(injected); }

        var fresh = Review();
        if (fresh.Candidates is not [FileSystemJunk verified] ||
            !string.Equals(verified.GetDisplayName(), target.FullName, StringComparison.Ordinal) ||
            !fresh.TryBeginRemoval(inventory, [verified], () => { }))
            throw new InvalidDataException("The verified fixture folder was not offered after removing the link.");
        try { fresh.Process(verified); }
        catch (InvalidOperationException) when (!Environment.UserInteractive && Directory.Exists(target.FullName))
        {
            Console.WriteLine($"Windows service session refused deletion of {name} without a desktop.");
            return;
        }
        if (Directory.Exists(target.FullName)) throw new InvalidDataException("The fixture was not removed.");
        Console.WriteLine($"Windows removed the verified installation after reviewing {count} executable markers.");
    }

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
            Directory.Delete(link);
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
