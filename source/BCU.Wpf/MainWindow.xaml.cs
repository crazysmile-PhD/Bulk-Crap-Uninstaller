using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using BCU.Wpf.Services;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Lists;
using UninstallTools.Uninstaller;

namespace BCU.Wpf;

public partial class MainWindow : Window
{
    private readonly DiscoveryService _discovery = new();
    private readonly UninstallService _uninstaller = new();
    private readonly AppIconConverter _detailIcons = new();
    private ICollectionView _view;
    private bool _busy;
    private bool _updatingSelection;
    private int _operationId;
    private bool _stopping;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private string _searchTerm = string.Empty;
    // All consumers read the same published generation. The grid binds directly to Entries.
    private InventorySnapshot _snapshot = InventorySnapshot.Empty;
    private IReadOnlyList<ApplicationUninstallerEntry> _inventory => _snapshot.Entries;
    private bool _inventoryComplete => _snapshot.Complete;
    private UninstallList _advancedList;
    private HashSet<ApplicationUninstallerEntry> _advancedMatches => _snapshot.Matches;
    private readonly AppPreferences _preferences;
    private readonly string _settingsWarning;

    public MainWindow()
    {
        _preferences = AppPreferences.Load(out _settingsWarning);
        AppLocalization.Apply(_preferences.Language);
        InitializeComponent();
        QuietCheck.IsChecked = _preferences.PreferQuiet;
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            _searchTerm = SearchBox.Text.Trim();
            RefreshView();
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_settingsWarning)) MessageBox.Show(this, _settingsWarning, AppLocalization.Text("SettingsTitle"));
        await LoadAppsAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAppsAsync();

    private async System.Threading.Tasks.Task<bool> LoadAppsAsync()
    {
        if (_busy) return false;
        InvalidateInventory();
        SetBusy(true, AppLocalization.Choose("正在查找已安装的应用…", "Finding installed applications…"));
        var operationId = _operationId;
        try
        {
            var progress = new Progress<string>(message =>
            {
                if (_busy && _operationId == operationId) StatusText.Text = message;
            });
            var apps = await _discovery.LoadAsync(progress);
            var nextInventory = apps.Where(x => x is not DemoApplicationEntry)
                .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            var nextMatches = _advancedList == null ? null : await System.Threading.Tasks.Task.Run(() => ApplicationListService.FindMatches(_advancedList, nextInventory).ToHashSet());
            var nextSnapshot = new InventorySnapshot(nextInventory, _discovery.Warnings.Count == 0, nextMatches);
            PublishInventory(nextSnapshot);
            StatusText.Text = AppLocalization.Choose($"发现 {apps.Count} 个应用。", $"Found {apps.Count} applications.");
            if (_discovery.Warnings.Count > 0)
            {
                var warning = AppLocalization.Choose("部分来源可能不完整：", "Some sources may be incomplete:") + Environment.NewLine + string.Join(Environment.NewLine, _discovery.Warnings);
                StatusText.Text += AppLocalization.Choose(" 部分来源不完整。", " Some sources were incomplete.");
                ShowDetails(AppLocalization.Choose("扫描警告", "Discovery warnings"), warning);
            }
            return true;
        }
        catch (Exception ex)
        {
            InvalidateInventory();
            StatusText.Text = AppLocalization.Choose("扫描失败；列表不可用，请重试刷新。", "Discovery failed; the list is unavailable. Please retry refresh.");
            MessageBox.Show(ActiveDialogOwner(), ex.Message, AppLocalization.Choose("扫描失败", "Discovery failed"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally { SetBusy(false); }
    }

    private bool MatchesSearch(object item)
    {
        if (item is not ApplicationUninstallerEntry app) return false;
        var query = _searchTerm;
        var matches = query.Length == 0 || (app.DisplayName?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)
               || (app.Publisher?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);
        return matches && (_advancedMatches == null || _advancedMatches.Contains(app)) && (FilterBox?.SelectedIndex ?? 0) switch
        {
            1 => app is not DemoApplicationEntry && app.IsValid && !app.IsProtected && app.UninstallPossible && app.UninstallerKind != UninstallerType.SimpleDelete,
            2 => app.IsProtected && app is not DemoApplicationEntry,
            _ => true
        };
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshView();
    private void RefreshView()
    {
        _view?.Refresh();
        if (CountText != null && _view != null)
        {
            var count = _view.Cast<object>().Count();
            CountText.Text = AppLocalization.Choose($"显示 {count} 项", $"Showing {count} items");
        }
    }
    private void AppsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingSelection) return;
        UpdateButtons();
        if (DetailName == null) return;
        var app = AppsGrid.SelectedItem as ApplicationUninstallerEntry;
        DetailIcon.Source = app == null ? null : (System.Windows.Media.ImageSource)_detailIcons.Convert(app, typeof(System.Windows.Media.ImageSource), null, System.Globalization.CultureInfo.CurrentCulture);
        DetailName.Text = app?.DisplayName ?? AppLocalization.Choose("尚未选择应用", "No application selected");
        DetailHint.Text = app == null ? AppLocalization.Choose("选择应用以查看详细信息", "Select an application to see its details") : app is DemoApplicationEntry ? AppLocalization.Choose("虚构的示例应用，未安装在此电脑上。", "Fictional example; not installed on this computer.") : AppsGrid.SelectedItems.Count > 1 ? AppLocalization.Choose($"已选择 {AppsGrid.SelectedItems.Count} 个应用，显示其中一项。", $"{AppsGrid.SelectedItems.Count} applications selected; showing one.") : AppLocalization.Choose("支持按住 Ctrl 选择多个项目", "Hold Ctrl to select multiple items");
        DetailPublisher.Text = string.IsNullOrWhiteSpace(app?.Publisher) ? "—" : app.Publisher;
        DetailVersion.Text = string.IsNullOrWhiteSpace(app?.DisplayVersion) ? "—" : app.DisplayVersion;
        DetailSizeDate.Text = app == null ? "—" : $"{app.EstimatedSize}  ·  {(app.InstallDate == DateTime.MinValue ? AppLocalization.Choose("日期未知", "Unknown date") : app.InstallDate.ToShortDateString())}";
        DetailLocation.Text = string.IsNullOrWhiteSpace(app?.InstallLocation) ? "—" : app.InstallLocation;
        DetailStatus.Text = app == null ? "—" : app is DemoApplicationEntry ? AppLocalization.Choose("示例 · 不会执行真实卸载", "Example · no real uninstall") : app.IsProtected ? AppLocalization.Choose("受保护 · 不可卸载", "Protected · cannot uninstall") : !app.IsValid || !app.UninstallPossible || app.UninstallerKind == UninstallerType.SimpleDelete ? AppLocalization.Choose("不支持在此卸载", "Cannot uninstall here") : AppLocalization.Choose("可使用卸载程序", "Uninstaller available");
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = AppsGrid.SelectedItems.Cast<ApplicationUninstallerEntry>()
            .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (selected.Length == 0) return;

        var blocked = selected.Count(x => x is DemoApplicationEntry || !x.IsValid || x.IsProtected || !x.UninstallPossible ||
                                          x.UninstallerKind == UninstallerType.SimpleDelete);
        if (blocked == selected.Length)
        {
            MessageBox.Show(this, AppLocalization.Choose("所选项目没有可用的卸载程序；受保护、无效和文件夹删除项目会跳过。", "None of the selected items has a supported uninstaller. Protected, invalid and folder-deletion items are skipped."),
                AppLocalization.Choose("没有可卸载的项目", "Nothing to uninstall"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var names = string.Join(Environment.NewLine, selected.Take(15).Select(x => "• " + x.DisplayName));
        if (selected.Length > 15) names += Environment.NewLine + AppLocalization.Choose($"…以及其他 {selected.Length - 15} 个项目", $"…and {selected.Length - 15} more items");
        var message = AppLocalization.Choose($"确定卸载所选的 {selected.Length} 个项目吗？", $"Uninstall the {selected.Length} selected items?") + Environment.NewLine + Environment.NewLine + names;
        var preferQuiet = QuietCheck.IsChecked == true;
        if (preferQuiet)
            message += Environment.NewLine + Environment.NewLine + AppLocalization.Choose("将优先使用静默卸载；不支持的项目会显示正常卸载程序。", "Quiet uninstall will be preferred; other applications will show their normal uninstaller.");
        if (blocked > 0)
            message += Environment.NewLine + Environment.NewLine + AppLocalization.Choose($"{blocked} 个受保护、无效或文件夹删除项目将被跳过。", $"{blocked} protected, invalid or folder-deletion items will be skipped.");
        if (MessageBox.Show(this, message, AppLocalization.Choose("确认卸载", "Confirm uninstall"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;

        SetBusy(true, AppLocalization.Choose("正在准备卸载…", "Preparing uninstall…"));
        var operationId = _operationId;
        _stopping = false;
        StopButton.Visibility = Visibility.Visible;
        StopButton.IsEnabled = true;
        var cleanupTargets = Array.Empty<ApplicationUninstallerEntry>();
        string reportText = null;
        Exception uninstallError = null;
        try
        {
            var progress = new Progress<string>(message =>
            {
                if (_busy && _operationId == operationId && !_stopping)
                    StatusText.Text = message;
            });
            var results = await _uninstaller.UninstallAsync(selected, progress, preferQuiet: preferQuiet);
            cleanupTargets = GetCompletedCleanupTargets(results);
            var report = new StringBuilder();
            foreach (var result in results)
            {
                var status = result.Status switch
                {
                    UninstallStatus.Completed => AppLocalization.Choose("已完成", "Completed"),
                    UninstallStatus.Failed => AppLocalization.Choose("失败", "Failed"),
                    UninstallStatus.Skipped => AppLocalization.Choose("已跳过", "Skipped"),
                    UninstallStatus.Protected => AppLocalization.Choose("受保护", "Protected"),
                    UninstallStatus.Invalid => AppLocalization.Choose("无效", "Invalid"),
                    UninstallStatus.Unconfirmed => AppLocalization.Choose("未确认：请在官方客户端完成并核实", "Unconfirmed: complete and verify in the official client"),
                    _ => result.Status.ToString()
                };
                report.Append(result.Entry.DisplayName).Append(": ").Append(status);
                if (!string.IsNullOrWhiteSpace(result.Error)) report.Append(" — ").Append(result.Error);
                report.AppendLine();
            }
            reportText = report.ToString();
            StatusText.Text = AppLocalization.Choose("卸载任务已结束，正在刷新列表…", "Uninstall task finished. Refreshing the list…");
        }
        catch (Exception ex)
        {
            uninstallError = ex;
            StatusText.Text = AppLocalization.Choose("卸载任务失败；正在刷新列表。", "Uninstall task failed; refreshing the list.");
        }
        finally
        {
            StopButton.Visibility = Visibility.Collapsed;
            // An uninstall can change the registry even when it fails or is stopped.
            // Do not allow later tools to act on the pre-operation snapshot.
            InvalidateInventory();
            SetBusy(false);
        }
        var refreshed = await LoadAppsAsync();
        if (reportText != null) ShowDetails(AppLocalization.Choose("卸载结果", "Uninstall results"), reportText);
        if (uninstallError != null) MessageBox.Show(this, uninstallError.Message, AppLocalization.Choose("卸载失败", "Uninstall failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        await OfferCleanupAsync(cleanupTargets, false, refreshed);
    }

    private async System.Threading.Tasks.Task OfferCleanupAsync(ApplicationUninstallerEntry[] cleanupTargets, bool forced, bool refreshed)
    {
        if (refreshed)
            StatusText.Text = _inventoryComplete
                ? (forced
                    ? AppLocalization.Choose("强制卸载任务已结束，列表已刷新。", "Forced uninstall task finished; list refreshed.")
                    : AppLocalization.Choose("卸载任务已结束，列表已刷新。", "Uninstall task finished; list refreshed."))
                : AppLocalization.Choose("列表已刷新，但部分来源不完整。", "List refreshed, but some sources were incomplete.");

        if (cleanupTargets.Length == 0) return;
        if (!CanOfferPostUninstallCleanup(refreshed, _inventoryComplete, _inventory.Count, cleanupTargets.Length))
        {
            MessageBox.Show(this,
                AppLocalization.Choose("无法扫描卸载残留，因为刷新后的应用清单不可用、不完整或为空。未执行残留扫描。", "Cannot scan for leftovers because the refreshed application inventory is unavailable, incomplete, or empty. No leftover scan was performed."),
                AppLocalization.Choose("无法扫描残留", "Cannot scan leftovers"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var prompt = forced
            ? AppLocalization.Choose($"是否扫描 {cleanupTargets.Length} 个已处理的应用，查找可能的残留？\n\n扫描结果只是推测，请逐项审查；不会自动删除。", $"Scan {cleanupTargets.Length} processed application(s) for possible leftovers?\n\nResults are estimates; review each item. Nothing will be deleted automatically.")
            : AppLocalization.Choose($"是否扫描 {cleanupTargets.Length} 个卸载程序已结束的应用，查找可能的残留？\n\n卸载程序结束不代表应用一定已被移除。扫描结果只是推测，请逐项审查；不会自动删除。", $"Scan for possible leftovers from {cleanupTargets.Length} completed uninstall(s)?\n\nAn uninstaller finishing does not guarantee that the application was removed. Results are estimates; review each item. Nothing will be deleted automatically.");
        if (MessageBox.Show(this,
                prompt,
                AppLocalization.Choose("扫描卸载残留", "Scan for leftovers"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.Yes) == MessageBoxResult.Yes)
        {
            new CleanupWindow(_inventory, cleanupTargets, false, _inventoryComplete, RefreshAfterChangeAsync) { Owner = this }.ShowDialog();
        }
        await System.Threading.Tasks.Task.CompletedTask;
    }

    internal static ApplicationUninstallerEntry[] GetCompletedCleanupTargets(IEnumerable<UninstallResult> results) =>
        results.Where(result => result.Status == UninstallStatus.Completed).Select(result => result.Entry).ToArray();

    internal static bool CanOfferPostUninstallCleanup(bool refreshSucceeded, bool inventoryComplete, int inventoryCount, int targetCount) =>
        refreshSucceeded && inventoryComplete && inventoryCount > 0 && targetCount > 0;

    private void ShowDetails(string title, string details)
    {
        var owner = ActiveDialogOwner();
        var window = new Window
        {
            Owner = owner, Title = title, Width = 600, Height = 360, MinWidth = 320, MinHeight = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = System.Windows.Media.Brushes.White
        };
        var content = new DockPanel { Margin = new Thickness(16) };
        var close = new Button { Content = AppLocalization.Choose("关闭", "Close"), MinWidth = 90, Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsCancel = true };
        close.Click += (_, _) => window.Close();
        DockPanel.SetDock(close, Dock.Bottom);
        content.Children.Add(close);
        content.Children.Add(new TextBox { Text = details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0) });
        window.Content = content;
        window.ShowDialog();
    }

    private Window ActiveDialogOwner() => Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? this;

    private void InvalidateInventory()
    {
        _view = null;
        _snapshot = InventorySnapshot.Empty;
        AppsGrid.ItemsSource = null;
        CountText.Text = AppLocalization.Choose("列表待刷新", "List needs refreshing");
    }

    private void PublishInventory(InventorySnapshot snapshot)
    {
        _snapshot = snapshot;
        AppsGrid.ItemsSource = snapshot.Entries;
        _view = CollectionViewSource.GetDefaultView(snapshot.Entries);
        _view.Filter = MatchesSearch;
        RefreshView();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        _stopping = true;
        _uninstaller.StopAfterCurrent();
        StopButton.IsEnabled = false;
        StatusText.Text = AppLocalization.Choose("等待当前卸载程序结束；将跳过剩余项目。", "Waiting for the current uninstaller; remaining items will be skipped.");
    }

    private void SetBusy(bool busy, string status = null)
    {
        if (busy) _operationId++;
        _busy = busy;
        if (status != null) StatusText.Text = status;
        AppsGrid.IsEnabled = !busy;
        SearchBox.IsEnabled = !busy;
        FilterBox.IsEnabled = !busy;
        QuietCheck.IsEnabled = !busy;
        ToolsMenu.IsEnabled = !busy;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (RefreshButton == null || UninstallButton == null || AppsGrid == null) return;
        RefreshButton.IsEnabled = !_busy;
        UninstallButton.IsEnabled = !_busy && AppsGrid.SelectedItems.Cast<ApplicationUninstallerEntry>().Any(x => x is not DemoApplicationEntry && x.IsValid && !x.IsProtected && x.UninstallPossible && x.UninstallerKind != UninstallerType.SimpleDelete);
        if (ForceUninstallButton != null) ForceUninstallButton.IsEnabled = !_busy && AppsGrid.SelectedItems.OfType<ApplicationUninstallerEntry>().Any(CanForceUninstall);
        if (SelectionText != null) SelectionText.Text = AppLocalization.Choose($"已选择 {AppsGrid.SelectedItems.Count} 项", $"{AppsGrid.SelectedItems.Count} selected");
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (!_busy) return;
        e.Cancel = true;
        MessageBox.Show(this, AppLocalization.Choose("当前操作尚未结束，请稍候再关闭窗口。", "The current operation is still running. Please wait before closing."), AppLocalization.Choose("操作进行中", "Operation in progress"),
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
