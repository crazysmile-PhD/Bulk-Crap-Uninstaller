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
    private sealed record IconSet(ImageList Images, Dictionary<ApplicationUninstallerEntry, int> Index);

    private readonly object _gate = new();
    private IconSet? _icons;
    private bool _disposed;

    internal ImageList? IconList => _icons?.Images;
    internal int ColumnImageGetter(ApplicationUninstallerEntry entry) => _icons?.Index.GetValueOrDefault(entry, -1) ?? -1;

    // Closing the owner can race a worker that is still preparing the next list.
    private IconSet? Exchange(IconSet? next)
    {
        lock (_gate)
        {
            if (_disposed) return next;
            var previous = _icons;
            _icons = next;
            return previous;
        }
    }

    internal void TakeFrom(UninstallerIconGetter pending)
    {
        var next = pending.Exchange(null);
        Exchange(next)?.Images.Dispose();
    }

    internal void UpdateIconList(IReadOnlyList<ApplicationUninstallerEntry> entries)
    {
        ImageList? images = null;
        try
        {
            images = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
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
            var next = new IconSet(images, map);
            images = null;
            Exchange(next)?.Images.Dispose();
        }
        finally { images?.Dispose(); }
    }

    public void Dispose()
    {
        IconSet? previous;
        lock (_gate)
        {
            _disposed = true;
            previous = _icons;
            _icons = null;
        }
        previous?.Images.Dispose();
    }
}
