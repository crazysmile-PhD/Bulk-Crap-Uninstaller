#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman;

namespace BulkCrapUninstaller.Functions.Tools;

internal static class InventoryFolders
{
    internal static void Open(IEnumerable<string?> paths, bool selectFile = false)
    {
        var targets = paths.OfType<string>().Where(WindowsCommands.IsDrivePath)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!MessageBoxes.OpenDirectoriesMessageBox(targets.Length)) return;
        try
        {
            foreach (var target in targets)
            {
                var start = selectFile && File.Exists(target)
                    ? WindowsCommands.ShowInExplorer(target)
                    : WindowsCommands.OpenDirectory(selectFile ? Path.GetDirectoryName(target) ?? string.Empty : target);
                using var explorer = Process.Start(start);
            }
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex))
        {
            MessageBoxes.OpenDirectoryError(ex);
        }
    }
}
