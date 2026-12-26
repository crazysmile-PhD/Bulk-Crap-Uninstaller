using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.WindowsInstaller;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Junk.Finders.Misc;

namespace BulkCrapUninstallerTests;

internal static class DeepCleanupProbe
{
    internal static int Run()
    {
        var id = Guid.NewGuid();
        var name = $"BCU-Fixture-{id:N}";
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var install = Path.Combine(local, name);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        var shortcut = Path.Combine(programs, $"Renamed-{id:N}.lnk");
        var exe = Path.Combine(install, "proof.exe");
        if (!Path.IsPathFullyQualified(local) || !Path.IsPathFullyQualified(roaming) ||
            FileSystemGuard.HasLink(local) || FileSystemGuard.HasLink(roaming) ||
            !Path.IsPathFullyQualified(programs) || FileSystemGuard.HasLink(programs) || Path.Exists(shortcut) ||
            Path.Exists(install) || !MsiProduct.IsMissing(id))
            throw new InvalidOperationException("A fresh local per-user MSI fixture is required.");

        var data = new RuntimeData(roaming, name, id.ToString("D"));
        var sibling = new RuntimeData(roaming, name + "-Neighbor", Guid.NewGuid().ToString("D"));
        data.RequireUnused();
        sibling.RequireUnused();
        var source = Directory.CreateTempSubdirectory("bcu-deep-");
        var package = Path.Combine(source.FullName, "fixture.msi");
        try
        {
            InstallerProbe.CreatePackage(package, id);
            Console.WriteLine($"Installing disposable per-user product {name}.");
            RunInstaller("/i", package, install);
            var app = InstallerProbe.ReadRegistration(id);
            var payload = Path.Combine(install, "proof.txt");
            if (!app.CanGenerateMsiCommand || app.BundleProviderKey != id || app.DisplayName != name ||
                File.ReadAllText(payload) != id.ToString("D"))
                throw new InvalidDataException("The installed MSI does not match the test product.");

            if (!string.Equals(app.ConfirmedInstallLocation, install, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Windows Installer did not publish the installation path.");
            ShortcutProbe.Write(shortcut, exe, string.Empty);
            data.Create();
            sibling.Create();
            RunInstaller("/x", id.ToString("B"));
            if (!RemovalPolicy.RegistrationRemoved(app) || File.Exists(payload))
                throw new InvalidDataException("Windows Installer did not remove the fixture.");
            data.Verify();
            sibling.Verify();
            Console.WriteLine($"After msiexec /x: one roaming folder ({data.FileBytes} marker bytes), one HKCU key and a renamed shortcut remain.");
            if (!File.Exists(shortcut)) throw new IOException("The renamed shortcut is missing.");
            VerifyCleanup(app, data, sibling, shortcut);
            return 0;
        }
        finally
        {
            try
            {
                if (!MsiProduct.IsMissing(id) && new MsiProduct(id).GetProperty("InstalledProductName") == name)
                    RunInstaller("/x", id.ToString("B"));
            }
            finally
            {
                if (File.Exists(shortcut) && !FileSystemGuard.HasLink(shortcut) &&
                    string.Equals(ShortcutTarget.Read(shortcut)?.Destination, exe, StringComparison.OrdinalIgnoreCase))
                    File.Delete(shortcut);
                data.Cleanup();
                sibling.Cleanup();
                File.Delete(package);
                File.Delete(Path.Combine(source.FullName, "proof.exe"));
                File.Delete(Path.Combine(source.FullName, "proof.txt"));
                source.Delete();
            }
        }
    }

    private static void RunInstaller(string operation, string target, string? location = null)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
        {
            UseShellExecute = false,
            ArgumentList = { operation, target, "/qn", "/norestart" }
        };
        if (location != null) start.ArgumentList.Add("ARPINSTALLLOCATION=" + location);
        using var process = Process.Start(start) ?? throw new IOException("Windows Installer did not start.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
    }

    private static void VerifyCleanup(ApplicationUninstallerEntry app, RuntimeData data, RuntimeData sibling, string shortcut)
    {
        var errors = new List<Exception>();
        var registry = new RegistryFactory(MsiProduct.EnumerateProducts(CancellationToken.None).ToArray());
        var remaining = registry.GetUninstallerEntries(_ => { }, errors.Add);
        if (errors.Count != 0) throw new AggregateException(errors);
        var inventory = new InventorySnapshot(remaining, true);
        CleanupReview Scan(JunkSearchMode mode)
        {
            var timer = Stopwatch.StartNew();
            var review = new CleanupReview(inventory, report => JunkManager.FindJunk([app], remaining,
                _ => { }, UninstallToolsGlobalConfig.StockProgramFiles, report, mode), afterUninstall: mode == JunkSearchMode.Deep);
            if (review.Warnings.Count != 0) throw new AggregateException(review.Warnings);
            Console.WriteLine($"{mode}: {review.Candidates.Count} candidates in {timer.ElapsedMilliseconds} ms.");
            return review;
        }

        var baseline = Scan(JunkSearchMode.Targeted);
        var deep = Scan(JunkSearchMode.Deep);
        if (baseline.Candidates.Count != 0 || deep.Candidates.Count < 3 ||
            deep.Candidates.Any(item => item.Source is not ShortcutTarget && item.Confidence.Recommended) ||
            deep.Candidates.Any(item => item.Application != app || item.Confidence.HasDirectEvidence != (item.Source is ShortcutTarget)) ||
            deep.Candidates.OfType<FileSystemJunk>().Single(item => item.Path is FileInfo) is not { Source: ShortcutTarget } link ||
            !string.Equals(link.ReviewedPath, shortcut, StringComparison.OrdinalIgnoreCase) ||
            deep.Candidates.OfType<FileSystemJunk>().Single(item => item.Path is DirectoryInfo &&
                string.Equals(item.ReviewedPath, data.Folder, StringComparison.OrdinalIgnoreCase)) is not { } folder ||
            deep.Candidates.OfType<RegistryKeyJunk>().Single(item => string.Equals(item.FullRegKeyPath, data.KeyPath,
                StringComparison.OrdinalIgnoreCase)) is not { Source: RegistryNameHints } key || key is RegistryValueJunk)
            throw new InvalidDataException("Expected the renamed shortcut and two unchecked suggestions.");

        data.Verify();
        if (!deep.TryBeginRemoval(inventory, [key, folder, link], () => { }) || deep.Actions.Count != 3)
            throw new InvalidOperationException("The explicit fixture selection was not accepted.");
        deep.Process(key);
        if (key.RegKeyExists()) throw new InvalidDataException("BCU left the fixture registry key behind.");
        try
        {
            deep.Process(link);
            deep.Process(folder);
        }
        catch (InvalidOperationException) when (!Environment.UserInteractive && Directory.Exists(data.Folder))
        {
            sibling.Verify();
            Console.WriteLine($"HKCU key removed for {app.DisplayName}. Windows service session blocked recycling. Neighboring data preserved.");
            return;
        }
        if (Path.Exists(data.Folder) || Path.Exists(shortcut) || deep.RemovedCount != 3) throw new InvalidDataException("BCU left the fixture folder behind.");
        sibling.Verify();
        Console.WriteLine($"After explicit Deep selection for {app.DisplayName}: 0 fixture folders, 0 fixture keys and 0 renamed shortcuts remain. Neighboring file and key unchanged.");
    }

    private sealed class RuntimeData(string root, string name, string marker)
    {
        internal string Folder { get; } = Path.Combine(root, name);
        private string FilePath => Path.Combine(Folder, "cache.txt");
        private string Subkey { get; } = @"Software\" + name;
        internal string KeyPath => Registry.CurrentUser.Name + "\\" + Subkey;
        internal long FileBytes => new FileInfo(FilePath).Length;

        internal void RequireUnused()
        {
            using var existing = Registry.CurrentUser.OpenSubKey(Subkey);
            if (existing != null || Path.Exists(Folder))
                throw new InvalidOperationException("The fixture name is already in use.");
        }

        internal void Create()
        {
            Directory.CreateDirectory(Folder);
            using (var writer = new StreamWriter(new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write)))
                writer.Write(marker);
            using var key = Registry.CurrentUser.CreateSubKey(Subkey);
            key.SetValue("Fixture", marker);
        }

        internal void Verify()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Subkey);
            if (key is not { SubKeyCount: 0, ValueCount: 1 } || key.GetValue("Fixture") as string != marker ||
                FileSystemGuard.HasLink(FilePath) || Directory.EnumerateFileSystemEntries(Folder).Single() != FilePath ||
                File.ReadAllText(FilePath) != marker)
                throw new InvalidDataException("The fixture data has changed.");
        }

        internal void Cleanup()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Subkey))
                if (key is { SubKeyCount: 0, ValueCount: 1 } && key.GetValue("Fixture") as string == marker)
                    Registry.CurrentUser.DeleteSubKey(Subkey);
            if (!Directory.Exists(Folder) || FileSystemGuard.HasLink(FilePath)) return;
            if (File.Exists(FilePath) && File.ReadAllText(FilePath) == marker) File.Delete(FilePath);
            Directory.Delete(Folder);
        }
    }
}
