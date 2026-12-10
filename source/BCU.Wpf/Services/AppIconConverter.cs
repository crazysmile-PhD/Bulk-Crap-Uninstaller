using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UninstallTools;

namespace BCU.Wpf.Services;

/// <summary>Supplies a visible icon even when an installed app has no usable icon.</summary>
public sealed class AppIconConverter : IValueConverter
{
    private static readonly ImageSource DemoIcon = MakeIcon(true);
    private static readonly ImageSource FallbackIcon = MakeIcon(false);
    private readonly ConcurrentDictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is DemoApplicationEntry) return DemoIcon;
        if (value is not ApplicationUninstallerEntry entry) return FallbackIcon;
        try
        {
            var icon = entry.GetIcon();
            if (icon != null) return FromIcon(icon);

            var path = Environment.ExpandEnvironmentVariables(entry.DisplayIcon ?? string.Empty).Trim().Trim('"');
            // DisplayIcon registry values can include an icon resource index after a comma.
            var comma = path.LastIndexOf(',');
            if (comma > 0 && int.TryParse(path[(comma + 1)..].Trim(), out _))
                path = path[..comma].Trim().Trim('"');
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return FallbackIcon;
            return _cache.GetOrAdd(path, ExtractIcon);
        }
        catch { return FallbackIcon; }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

    private static ImageSource ExtractIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            return icon == null ? FallbackIcon : FromIcon(icon);
        }
        catch { return FallbackIcon; }
    }

    private static ImageSource FromIcon(System.Drawing.Icon icon)
    {
        var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
        source.Freeze();
        return source;
    }

    private static ImageSource MakeIcon(bool demo)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            var background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(demo ? "#6757D9" : "#E8ECF5"));
            dc.DrawRoundedRectangle(background, null, new Rect(0, 0, 40, 40), 10, 10);
            if (demo)
            {
                dc.DrawRoundedRectangle(Brushes.White, null, new Rect(10, 8, 20, 24), 3, 3);
                var pen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8B7CEB")), 2);
                dc.DrawLine(pen, new Point(14, 15), new Point(26, 15));
                dc.DrawLine(pen, new Point(14, 20), new Point(26, 20));
                dc.DrawLine(pen, new Point(14, 25), new Point(22, 25));
            }
            else
            {
                var fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A1B9"));
                dc.DrawRoundedRectangle(fill, null, new Rect(9, 10, 22, 20), 3, 3);
                dc.DrawLine(new Pen(Brushes.White, 2), new Point(9, 16), new Point(31, 16));
            }
        }
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
