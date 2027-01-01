#nullable enable
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Forms.Tools;
using Klocman.Resources;
using ModelList;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.Ratings;

internal sealed class RatingManagerWrapper(Action<ApplicationUninstallerEntry[], Point>? rate = null,
    Func<UninstallerRatingManager>? load = null, Action<Exception>? report = null)
{
    private UninstallerRatingManager? _ratings;
    private ModelListView<ApplicationUninstallerEntry>? _list;

    internal void BindRatingColumn(ModelColumn<ApplicationUninstallerEntry> column, ModelListView<ApplicationUninstallerEntry> list,
        SettingBinder<Settings> settings, object tag)
    {
        InitializeRatingColumn(column, list);
        settings.Subscribe((_, args) =>
        {
            if (list.IsDisposed || list.Disposing) return;
            var previous = _ratings;
            Exception? failure = null;
            try
            {
                if (!args.NewValue) _ratings = null;
                else _ratings ??= load?.Invoke() ?? new UninstallerRatingManager(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BCUninstaller"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                failure = error;
            }

            // Rebuilding columns also rebuilds cached rows, groups and sort order.
            // A successful retry may replace the data without changing availability.
            if (column.IsAvailable != args.NewValue) list.SetColumnAvailable(column, args.NewValue);
            else if (previous != _ratings) list.Rebuild();

            if (failure == null) return;
            if (report != null) report(failure);
            else PremadeDialogs.GenericError(failure);
        }, s => s.MiscUserRatings, tag);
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
