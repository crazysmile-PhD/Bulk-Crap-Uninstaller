/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ModelList;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Forms.Tools;
using Klocman.Resources;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.Ratings
{
    internal class RatingManagerWrapper
    {
        private readonly UninstallerRatingManager _ratingManager = new(Settings.Default.MiscUserId, () => Program.HomeServerClient);

        private readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;

        public void ProcessGatheredRatings()
        {
            if (_settings.Settings.MiscUserRatings)
            {
                new Thread(() =>
                {
                    try
                    {
                        _ratingManager.UploadRatings();
                    }
                    catch
                    {

                    }
                    try
                    {
                        _ratingManager.SerializeCache(Program.AssemblyLocation);
                    }
                    catch
                    {
                        FlushRatings();
                    }
                })
                { IsBackground = false, Name = "ProcessRatingDispose_Thread" }.Start();
            }
            else
            {
                FlushRatings();
            }
        }

        public void InitializeRatingColumn(ModelColumn<ApplicationUninstallerEntry> olvColumnRating, ModelListView<ApplicationUninstallerEntry> uninstallerObjectListView)
        {
            olvColumnRating.Value = x =>
            {
                var entry = x as ApplicationUninstallerEntry;
                return string.IsNullOrEmpty(entry?.RatingId)
                    ? RatingEntry.NotAvailable
                    : _ratingManager.GetRating(entry.RatingId);
            };

            olvColumnRating.PaintCell = (graphics, bounds, entry, foreground) =>
                RatingRenderer.Draw(graphics, bounds, (RatingEntry)olvColumnRating.Value(entry), uninstallerObjectListView.Font, foreground);

            olvColumnRating.GroupBy = x =>
            {
                var model = x as ApplicationUninstallerEntry;

                if (!_settings.Settings.MiscUserRatings
                    || string.IsNullOrEmpty(model?.RatingId)
                    || _ratingManager.RemoteRatingCount <= 0)
                    return Localisable.NotAvailable;

                var rating = _ratingManager.GetRating(model.RatingId);
                if (rating.MyRating.HasValue)
                    return string.Format("Your rating: {0}", RatingEntry.ToRating(rating.MyRating.Value));
                else if (rating.AverageRating.HasValue)
                    return string.Format("Average rating: {0}", RatingEntry.ToRating(rating.AverageRating.Value));
                else
                    return CommonStrings.Unknown;
            };

            uninstallerObjectListView.CellClick += (x, y) =>
            {
                if (y.Column != olvColumnRating)
                    return;

                RateEntries([y.Model], uninstallerObjectListView.PointToScreen(y.Location));
            };
        }

        public void RateEntries(ApplicationUninstallerEntry[] entries, Point location)
        {
            if (!_settings.Settings.MiscUserRatings)
            {
                MessageBoxes.RatingsDisabled();
            }
            else if (!entries.Any() || entries.All(x => string.IsNullOrEmpty(x.RatingId)))
            {
                MessageBoxes.RatingUnavailable();
            }
            else
            {
                var title = entries.Length == 1
                    ? entries[0].DisplayName
                    : string.Format(CultureInfo.CurrentCulture, Localisable.RateTitle_Counted, entries.Length);

                var result = RatingPopup.ShowRateDialog(MessageBoxes.DefaultOwner, title, location);

                if (result == UninstallerRating.Unknown)
                    return;

                foreach (var entry in entries.Where(x => !string.IsNullOrEmpty(x.RatingId)))
                {
                    _ratingManager.SetMyRating(entry.RatingId, result);
                }
            }
        }

        public void InitializeRatings()
        {
            if (_settings.Settings.MiscUserRatings)
            {
                new Thread(() =>
                {
                    try
                    {
                        _ratingManager.DeserializeCache(Program.AssemblyLocation);
                    }
                    catch (Exception ex)
                    {
                        FlushRatings();
                        PremadeDialogs.GenericError(ex);
                    }

                    if (_ratingManager.RemoteRatingCount > 0 &&
                        (DateTime.Now - _settings.Settings.MiscRatingCacheDate).Duration() < _settings.Settings._CacheUpdateRate)
                        return;

                    if (!WindowsTools.IsNetworkAvailable())
                        return;

                    try
                    {
                        _ratingManager.FetchRatings();
                        _settings.Settings.MiscRatingCacheDate = DateTime.Now;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex);
                    }
                })
                { IsBackground = false, Name = "ProcessRatingInit_Thread" }.Start();
            }
            else
            {
                FlushRatings();
            }
        }

        private void FlushRatings()
        {
            try
            {
                _ratingManager.ClearRatings();
                UninstallerRatingManager.DeleteCache(Program.AssemblyLocation);
            }
            catch
            {

            }

            _settings.Settings.MiscRatingCacheDate = DateTime.MinValue;
        }
    }
}