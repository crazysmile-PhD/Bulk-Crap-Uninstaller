#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Klocman;
using Klocman.Tools;
using UninstallTools.Startup;

namespace BulkCrapUninstaller.Forms;

// The entire snapshot is assembled on one background thread. Only the form owns
// the ImageList after publication. An application name is not a unique image key.
internal sealed class StartupListData : IDisposable
{
    private readonly Dictionary<string, (int Index, string? Publisher)> _details = new(StringComparer.OrdinalIgnoreCase);
    internal ImageList Images { get; } = new() { ColorDepth = ColorDepth.Depth32Bit };
    internal IReadOnlyList<StartupEntryBase> Items { get; }

    private StartupListData(List<StartupEntryBase> items) => Items = items;

    internal int ImageIndex(StartupEntryBase entry) =>
        entry.CommandFilePath is { } file ? _details.GetValueOrDefault(file, (-1, null)).Index : -1;

    internal string? Publisher(StartupEntryBase entry) =>
        entry.CommandFilePath is { } file ? _details.GetValueOrDefault(file).Publisher : null;

    internal string Export(StartupEntryBase entry) =>
        $"{entry.ProgramName} | {Publisher(entry)} | {entry.ParentLongName} | {entry.Command}";

    private static string? CompanyName(string path)
    {
        try { return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).CompanyName : null; }
        catch (Exception ex) when (ExternalFailure.Deployment(ex)) { return null; }
    }

    internal static StartupListData Read(IEnumerable<StartupDiscoverySource> sources, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var items = new List<StartupEntryBase>();
        var data = new StartupListData(items);
        try
        {
            foreach (var entry in StartupManager.GetAllStartupItems(sources, static ex => throw ex))
            {
                cancellation.ThrowIfCancellationRequested();
                items.Add(entry);
                if (entry.CommandFilePath is not { } file || !WindowsCommands.IsDrivePath(file) || data._details.ContainsKey(file))
                    continue;
                using var icon = DrawingTools.TryExtractAssociatedIcon(file);
                var index = -1;
                if (icon != null)
                {
                    index = data.Images.Images.Count;
                    data.Images.Images.Add(icon);
                }
                data._details.Add(file, (index, CompanyName(file)));
            }
            cancellation.ThrowIfCancellationRequested();
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    public void Dispose() => Images.Dispose();
}
