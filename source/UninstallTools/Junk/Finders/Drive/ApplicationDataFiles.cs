#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using Klocman;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk.Finders.Drive;

internal sealed partial class ApplicationDataHints
{
    private static readonly string[] SiblingSuffixes =
        ["rc", "displayrc", "shortcutsrc", "openglrc", ".ini", ".cfg", ".log", "-sysinfo.log"];

    // A profile can contain a mixture of settings, logs and irreplaceable work.
    // List individual hints so the user can choose without selecting that tree.
    private List<FileSystemJunk> ReviewFiles(DirectoryInfo folder, ApplicationUninstallerEntry target)
    {
        var files = new List<FileSystemJunk>();
        var name = folder.Name;
        var exact = name.Equals(target.DisplayNameTrimmed, StringComparison.OrdinalIgnoreCase);
        var evidence = exact ? ConfidenceRecords.ProductNamePerfectMatch : ConfidenceRecords.ProductNameDodgyMatch;
        try
        {
            if (FileSystemGuard.HasLink(folder.FullName)) return [];
            foreach (var path in FileSystemGuard.Files(folder.FullName, false, _folderBudget,
                         static (ref FileSystemEntry entry) => entry.ToFullPath()))
                if (IsProfileArtifact(Path.GetFileName(path), name)) Add(path);

            // Some applications keep resources under Roaming\Product and
            // Productrc or Product.log directly under Local. Never glob those roots.
            if (exact || (name.Length >= 4 && target.DisplayName.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var root in _roots)
                {
                    if (IsMenu(root) || !Directory.Exists(root) || FileSystemGuard.HasLink(root)) continue;
                    foreach (var suffix in SiblingSuffixes)
                    {
                        var path = Path.Combine(root, name + suffix);
                        _folderBudget.Count(2L * path.Length);
                        if (File.Exists(path)) Add(path);
                    }
                }
            }
        }
        catch (Exception ex) when (!_folderBudget.Exhausted && ExternalFailure.Path(ex))
        {
            Trace.WriteLine(ex);
        }
        return files;

        void Add(string path)
        {
            if (RecoveryData.IsProtectedPath(path) || FileSystemGuard.HasLink(path) ||
                !FileSystemGuard.IsCanonicalPath(path) || !RemovalLocations.Default.Allows(path, directory: false)) return;
            var hint = new FileSystemJunk(new FileInfo(path), target, this);
            hint.Confidence.Add(evidence with { Ambiguous = true });
            files.Add(hint);
        }
    }

    private static bool IsProfileArtifact(string file, string product) =>
        file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
        file.Equals("version.dat", StringComparison.OrdinalIgnoreCase) ||
        file.Equals(product + "-settings.txt", StringComparison.OrdinalIgnoreCase) ||
        (file.StartsWith(product + "_", StringComparison.OrdinalIgnoreCase) &&
         file.EndsWith("_Default_Resources.bundle", StringComparison.OrdinalIgnoreCase));
}
