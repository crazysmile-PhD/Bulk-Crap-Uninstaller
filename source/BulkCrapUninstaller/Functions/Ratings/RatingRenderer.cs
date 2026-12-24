using System;
using System.Drawing;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Resources;

namespace BulkCrapUninstaller.Functions.Ratings;

internal static class RatingRenderer
{
    private static readonly Image[] Colors = [Resources.rating1, Resources.rating3, Resources.rating4, Resources.rating5];
    private static readonly Image Star = Resources.star;

    internal static void Draw(Graphics graphics, Rectangle bounds, RatingEntry rating, Font font, Color foreground)
    {
        if ((rating.MyRating ?? rating.AverageRating) is not { } value)
        {
            var text = rating == RatingEntry.NotAvailable ? Localisable.NotAvailable : CommonStrings.Unknown;
            TextRenderer.DrawText(graphics, text, font, bounds, foreground, TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            return;
        }

        var count = value switch { <= -8 => 1, <= 0 => 2, < 8 => 3, _ => 4 };
        var image = rating.MyRating.HasValue || Settings.Default.MiscColorblind ? Star : Colors[count - 1];
        var height = Math.Min(image.Height, Math.Min(bounds.Height, (bounds.Width - 3) / 4));
        if (height <= 0) return;
        var target = new Rectangle(bounds.Left + 1, bounds.Top + (bounds.Height - height) / 2, height, height);
        for (var i = 0; i < count; i++)
        {
            graphics.DrawImage(image, target);
            target.X += height + 1;
        }
    }
}
