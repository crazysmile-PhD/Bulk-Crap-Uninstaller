#nullable enable
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Forms.Tools;
using Klocman.Resources;
using ModelList;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.Ratings;

internal sealed class RatingManagerWrapper(Action<ApplicationUninstallerEntry[], Point>? rate = null)
{
    private UninstallerRatingManager? _ratings;
    private ModelListView<ApplicationUninstallerEntry>? _list;

    internal void InitializeRatings()
    {
        if (!Settings.Default.MiscUserRatings)
        {
            _ratings = null;
            return;
        }
        try
        {
            _ratings ??= new UninstallerRatingManager(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BCUninstaller"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            PremadeDialogs.GenericError(error);
        }
    }

    private UninstallerRating? Read(ApplicationUninstallerEntry entry) =>
        string.IsNullOrEmpty(entry.RatingId) ? null : _ratings?.GetRating(entry.RatingId);

    private static string Title(object? value) => value switch
    {
        UninstallerRating.Good => "★★★",
        UninstallerRating.Neutral => "★★",
        UninstallerRating.Bad => "★",
        UninstallerRating.Unknown => CommonStrings.Unknown,
        _ => Localisable.NotAvailable
    };

    internal void InitializeRatingColumn(ModelColumn<ApplicationUninstallerEntry> column, ModelListView<ApplicationUninstallerEntry> list)
    {
        _list = list;
        column.HandlesClick = true;
        column.Value = entry => Read(entry);
        column.Format = Title;
        column.GroupTitle = Title;
        list.CellClick += (_, cell) =>
        {
            if (cell.Column == column) (rate ?? RateEntries)([cell.Model], list.PointToScreen(cell.Location));
        };
    }

    internal void RateEntries(ApplicationUninstallerEntry[] entries, Point location)
    {
        if (!Settings.Default.MiscUserRatings)
        {
            MessageBoxes.RatingsDisabled();
            return;
        }
        var targets = entries.Where(entry => !string.IsNullOrEmpty(entry.RatingId)).ToArray();
        if (targets.Length == 0 || _ratings == null)
        {
            MessageBoxes.RatingUnavailable();
            return;
        }
        var title = targets.Length == 1 ? targets[0].DisplayName :
            UiText.Format(Localisable.RateTitle_Counted, targets.Length);
        var result = RatingPopup.ShowRateDialog(MessageBoxes.DefaultOwner, title, location);
        if (result == UninstallerRating.Unknown) return;
        try
        {
            _ratings.SetRatings(targets.Select(entry => entry.RatingId).OfType<string>(), result);
            _list?.RefreshObjects(targets);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            PremadeDialogs.GenericError(error);
        }
    }
}
