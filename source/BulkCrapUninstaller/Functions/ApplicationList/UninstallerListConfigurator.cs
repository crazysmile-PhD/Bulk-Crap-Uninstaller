/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ModelList;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Localising;
using Klocman.Resources;
using UninstallTools;
using Klocman.Forms.Tools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal class UninstallerListConfigurator : IDisposable
    {
        private readonly FilterCondition _filteringFilterCondition = new() { FilterText = string.Empty };
        private readonly ModelListView<ApplicationUninstallerEntry> _listView;
        private readonly MainWindow _reference;

        private readonly Timer _updateThrottleTimer;

        private readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;

        public UninstallerListConfigurator(MainWindow reference)
        {
            _reference = reference;
            _listView = reference.uninstallerObjectListView;

            _reference.filterEditor1.TargetFilterCondition = _filteringFilterCondition;

            _updateThrottleTimer = new Timer { Interval = 150 };
            _updateThrottleTimer.Tick += (sender, args) =>
            {
                _updateThrottleTimer.Stop();
                _listView.Rebuild();
            };

            SetupListView();

            RatingManagerWrapper = new RatingManagerWrapper();
            RatingManagerWrapper.InitializeRatingColumn(_reference.olvColumnRating, _reference.uninstallerObjectListView);
            _reference.FormClosed += (x, y) => { RatingManagerWrapper.ProcessGatheredRatings(); };

            _settings.Subscribe((sender, args) => RatingManagerWrapper.InitializeRatings(), x => x.MiscUserRatings, this);
        }

        public ITestEntry FilteringOverride { get; set; }

        public RatingManagerWrapper RatingManagerWrapper { get; }

        public void Dispose()
        {
            _updateThrottleTimer.Dispose();
        }

        public event EventHandler ViewChanged;

        public IEnumerable<Filter> GenerateEquivalentFilter()
        {
            var results = new List<Filter>();

            if (string.IsNullOrEmpty(_filteringFilterCondition.FilterText))
                results.Add(new Filter("Include all", false, new FilterCondition("!",
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned))
                { InvertResults = true }));
            else
                results.Add(new Filter(_filteringFilterCondition.FilterText, false,
                    (FilterCondition)_filteringFilterCondition.Clone()));

            if (_settings.Settings.FilterHideMicrosoft)
                results.Add(new Filter("Published by Microsoft", true, new FilterCondition("Microsoft",
                    ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.Publisher))));

            if (!_settings.Settings.FilterShowStoreApps)
                results.Add(new Filter("Store Apps", true, new FilterCondition(nameof(UninstallerType.StoreApp),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));

            if (!_settings.Settings.FilterShowWinFeatures)
                results.Add(new Filter("Windows Features", true,
                    new FilterCondition(nameof(UninstallerType.WindowsFeature),
                        ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));

            if (!_settings.Settings.AdvancedDisplayOrphans)
                results.Add(new Filter("Orphaned apps", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned))));

            if (!_settings.Settings.FilterShowProtected)
                results.Add(new Filter("Protected apps", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected))));

            if (!_settings.Settings.FilterShowSystemComponents)
                results.Add(new Filter("System Components", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.SystemComponent))));

            if (!_settings.Settings.FilterShowUpdates)
                results.Add(new Filter("Updates", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsUpdate))));

            if (!_settings.Settings.FilterShowTweaks)
                results.Add(new Filter("Tweaks", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsScriptTweak))));

            return results;
        }

        private bool ListViewFilter(ApplicationUninstallerEntry entry)
        {

            if (FilteringOverride != null)
                return FilteringOverride.TestEntry(entry) == true &&
                       (string.IsNullOrEmpty(_filteringFilterCondition.FilterText) || _filteringFilterCondition.TestEntry(entry) == true);

            if (_settings.Settings.FilterHideMicrosoft && !string.IsNullOrEmpty(entry.Publisher) &&
                entry.Publisher.Contains("Microsoft"))
                return false;

            if (!_settings.Settings.FilterShowStoreApps && entry.UninstallerKind == UninstallerType.StoreApp)
                return false;

            if (!_settings.Settings.FilterShowWinFeatures && entry.UninstallerKind == UninstallerType.WindowsFeature)
                return false;

            if (!_settings.Settings.AdvancedDisplayOrphans && entry.IsOrphaned) return false;

            if (!_settings.Settings.FilterShowProtected && entry.IsProtected) return false;

            if (!_settings.Settings.FilterShowSystemComponents && entry.SystemComponent) return false;

            if (!_settings.Settings.FilterShowUpdates && entry.IsUpdate) return false;

            if (!_settings.Settings.FilterShowTweaks && entry.IsScriptTweak)
                return false;

            if (string.IsNullOrEmpty(_filteringFilterCondition.FilterText)) return true;

            return _filteringFilterCondition.TestEntry(entry) == true;
        }

        public void SetupListView()
        {
            _reference.olvColumnCustomNote.Value = entry => entry.CustomNote;
            _reference.olvColumnProtected.Value = entry => entry.IsProtected;
            _reference.olvColumnAbout.FollowLink = entry =>
            {
                if (entry.GetAboutUri() is { Scheme: "https" or "http" } uri)
                    PremadeDialogs.StartProcessSafely(uri.AbsoluteUri);
            };

            _reference.olvColumnDisplayName.Value = entry => entry.DisplayName;
            _reference.olvColumnDisplayName.GroupBy = ListViewDelegates.GetFirstCharGroupKeyGetter;

            _reference.olvColumnStartup.Value = entry => entry.HasStartups.ToYesNo();

            _reference.olvColumnPublisher.Value = entry => entry.Publisher;
            _reference.olvColumnPublisher.GroupBy = ListViewDelegates.ColumnPublisherGroupKeyGetter;

            _reference.olvColumnDisplayVersion.Value = entry => entry.DisplayVersion;
            _reference.olvColumnDisplayVersion.GroupBy = ListViewDelegates.DisplayVersionGroupKeyGetter;

            _reference.olvColumnUninstallString.Value = ListViewDelegates.ColumnUninstallStringGetter;
            _reference.olvColumnUninstallString.GroupBy = ListViewDelegates.ColumnUninstallStringGroupKeyGetter;

            _reference.olvColumnQuietUninstallString.Value = ListViewDelegates.ColumnQuietUninstallStringGetter;
            _reference.olvColumnQuietUninstallString.GroupBy = ListViewDelegates.ColumnQuietUninstallStringGroupKeyGetter;

            _reference.olvColumnInstallDate.Value = entry => entry.InstallDate.Date;

            _reference.olvColumnInstallDate.Format = x =>
            {
                if (x is not DateTime time) return Localisable.Empty;
                try
                {
                    return time.IsDefault() ? Localisable.Empty : time.ToShortDateString();
                }
                catch (SystemException)
                {
                    return Localisable.NotAvailable;
                }
            };

            _reference.olvColumnGuid.Value = ListViewDelegates.ColumnGuidAspectGetter;
            _reference.olvColumnGuid.GroupBy = ListViewDelegates.ColumnGuidGroupKeyGetter;

            _reference.olvColumnSystemComponent.Value = entry => entry.SystemComponent;
            _reference.olvColumnSystemComponent.Format = ListViewDelegates.BoolToYesNoAspectConverter;
            _reference.olvColumnSystemComponent.GroupTitle = ListViewDelegates.BoolToYesNoAspectConverter;

            _reference.olvColumnCertificate.Value = y => ApplicationListConstants.GetApplicationCertificateText(y);

            _reference.olvColumnIntegrity.Value = y => ApplicationListConstants.GetApplicationIntegrityText(y);
            _reference.olvColumnIntegrity.Format = x => x is string[] arr ? string.Join(", ", arr) : x?.ToString();

            _reference.olvColumnIs64.Value =
                y => y.Is64Bit.GetLocalisedName();

            _reference.olvColumnProtected.Format = ListViewDelegates.BoolToYesNoAspectConverter;
            _reference.olvColumnProtected.GroupTitle = ListViewDelegates.BoolToYesNoAspectConverter;

            _reference.olvColumnInstallLocation.Value = entry => entry.InstallLocation;
            _reference.olvColumnInstallLocation.GroupBy = ListViewDelegates.ColumnInstallLocationGroupKeyGetter;

            _reference.olvColumnInstallSource.Value = entry => entry.InstallSource;
            _reference.olvColumnInstallSource.GroupBy = ListViewDelegates.ColumnInstallSourceGroupKeyGetter;

            _reference.olvColumnRegistryKeyName.Value = entry => entry.RegistryKeyName;

            _reference.olvColumnUninstallerKind.Value =
                y => y.UninstallerKind.GetLocalisedName();

            _reference.olvColumnAbout.Value = entry => entry.AboutUrl;
            _reference.olvColumnAbout.GroupBy = x =>
            {
                var entry = x as ApplicationUninstallerEntry;
                var aboutUri = entry?.GetAboutUri();
                return aboutUri?.Host ?? Localisable.Empty;
            };

            _reference.olvColumnSize.TextAlign = HorizontalAlignment.Right;
            _reference.olvColumnSize.Value = ListViewDelegates.ColumnSizeAspectGetter;
            _reference.olvColumnSize.Format = ListViewDelegates.AspectToStringConverter;
            _reference.olvColumnSize.GroupBy = ListViewDelegates.ColumnSizeGroupKeyGetter;
            _reference.olvColumnSize.GroupTitle = x => x is long num and > 0 ? FileSize.GetUnitName(num) : CommonStrings.Unknown;

            _listView.Rows.Primary = _reference.olvColumnDisplayName;
            _listView.Rows.Secondary = _reference.olvColumnPublisher;
            _listView.Rows.Direction = SortOrder.Ascending;

            _listView.Rows.Filter = ListViewFilter;

            _listView.FormatRow = (entry, item) => item.BackColor = ApplicationListConstants.GetApplicationBackColor(entry);
            _listView.ViewChanged += (sender, args) => ViewChanged?.Invoke(sender, args);
        }

        public void UpdateColumnFiltering(bool anyUninstallers)
        {
            _listView.EmptyListMsg = anyUninstallers
                ? Localisable.SearchNothingFoundMessage
                : null;

            _updateThrottleTimer.Stop();
            _updateThrottleTimer.Start();
        }
    }
}
