#nullable enable annotations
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
using Klocman.Resources;
using UninstallTools;
using Klocman.Forms.Tools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal class UninstallerListConfigurator : IDisposable
    {
        private readonly DesktopFilter _filter;
        private bool _anyUninstallers;
        private readonly ModelListView<ApplicationUninstallerEntry> _listView;
        private readonly MainWindow _reference;

        private readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;

        public UninstallerListConfigurator(MainWindow reference)
        {
            _reference = reference;
            _listView = reference.uninstallerObjectListView;

            _filter = new DesktopFilter(_settings.Settings);
            _reference.filterEditor1.TargetFilterCondition = _filter.Search;

            SetupListView();

            RatingManagerWrapper = new RatingManagerWrapper();
            RatingManagerWrapper.InitializeRatingColumn(_reference.olvColumnRating, _reference.uninstallerObjectListView);

            _settings.Subscribe((sender, args) => RatingManagerWrapper.InitializeRatings(), x => x.MiscUserRatings, this);
        }

        public UninstallList? FilteringOverride
        {
            get => _filter.Advanced;
            set => _filter.Advanced = value;
        }

        public RatingManagerWrapper RatingManagerWrapper { get; }

        public void Dispose()
        {
            _settings.RemoveHandlers(this);
        }

        public event EventHandler? ViewChanged;

        public IEnumerable<Filter> GenerateEquivalentFilter() => _filter.GenerateEquivalentFilter();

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
                catch (ArgumentOutOfRangeException)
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

            _reference.olvColumnAbout.Value = entry => entry.WebsiteText;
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

            if (_listView.Rows.Primary == null)
            {
                _listView.Rows.Primary = _reference.olvColumnDisplayName;
                _listView.Rows.Direction = SortOrder.Ascending;
            }
            _listView.Rows.Secondary = _reference.olvColumnPublisher;

            _filter.Attach(_listView.Rows);

            _listView.FormatRow = (entry, item) => item.BackColor = ApplicationListConstants.GetApplicationBackColor(entry);
            _listView.ViewChanged += (sender, args) =>
            {
                _listView.EmptyListMsg = _filter.EmptyMessage(_anyUninstallers);
                ViewChanged?.Invoke(sender, args);
            };
        }

        public void UpdateColumnFiltering(bool anyUninstallers)
        {
            _anyUninstallers = anyUninstallers;
            _listView.ScheduleFilterRefresh();
        }
    }
}
