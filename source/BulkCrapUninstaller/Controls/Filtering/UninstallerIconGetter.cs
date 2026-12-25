#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Controls.Filtering;

internal sealed class UninstallerIconGetter : IDisposable
{
    private Dictionary<ApplicationUninstallerEntry, int> _icons = new(ReferenceEqualityComparer.Instance);
    internal ImageList? IconList { get; private set; }

    internal int ColumnImageGetter(ApplicationUninstallerEntry entry) => _icons.GetValueOrDefault(entry, -1);

    internal void UpdateIconList(IReadOnlyList<ApplicationUninstallerEntry> entries)
    {
        var images = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
        try
        {
            var map = new Dictionary<ApplicationUninstallerEntry, int>(entries.Count, ReferenceEqualityComparer.Instance);
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            images.Images.Add(SystemIcons.Application);
            images.Images.Add(SystemIcons.Exclamation);
            images.Images.Add(SystemIcons.Shield);
            using var installer = DrawingTools.TryExtractAssociatedIcon(Path.Combine(Environment.SystemDirectory, "msiexec.exe"));
            images.Images.Add(installer ?? SystemIcons.Application);
            foreach (var entry in entries)
            {
                var icon = entry.IconBitmap;
                if (icon == null) continue;
                try
                {
                    var index = images.Images.Count;
                    images.Images.Add(icon);
                    map.Add(entry, index);
                    if (!string.IsNullOrEmpty(entry.DisplayName)) names.TryAdd(entry.DisplayName, index);
                }
                catch (ArgumentException) { }
                catch (Win32Exception) { }
            }
            foreach (var entry in entries)
            {
                if (map.ContainsKey(entry)) continue;
                map[entry] = entry.ParentKeyName is { Length: > 0 } parent && names.TryGetValue(parent, out var inherited)
                    ? inherited
                    : entry.ParentKeyName == "OperatingSystem" || entry.IsUpdate || entry.UninstallerKind == UninstallerType.WindowsFeature
                        ? 2 : entry.UninstallerKind is UninstallerType.Msiexec or UninstallerType.SdbInst ? 3 : entry.IsValid ? 0 : 1;
            }
            _icons = map;
            IconList = images;
        }
        catch
        {
            images.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        IconList?.Dispose();
        IconList = null;
        _icons.Clear();
    }
}
