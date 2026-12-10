using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using BCU.Wpf.Services;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Lists;

namespace BCU.Wpf;

public partial class MainWindow
{
    private void SelectAll_Click(object sender, RoutedEventArgs e) => ChangeSelection(() => AppsGrid.SelectAll());

    private void SelectNone_Click(object sender, RoutedEventArgs e) => ChangeSelection(() => AppsGrid.UnselectAll());

    private void InvertSelection_Click(object sender, RoutedEventArgs e) => ChangeSelection(() =>
    {
        var previouslySelected = AppsGrid.SelectedItems.Cast<object>().ToHashSet();
        var inverse = AppsGrid.Items.Cast<object>().Where(item => !previouslySelected.Contains(item)).ToArray();
        AppsGrid.UnselectAll();
        foreach (var item in inverse) AppsGrid.SelectedItems.Add(item);
    });

    private void ChangeSelection(Action change)
    {
        if (_busy) return;
        _updatingSelection = true;
        try { change(); }
        finally
        {
            _updatingSelection = false;
            AppsGrid_SelectionChanged(this, null);
        }
    }

    private ApplicationUninstallerEntry[] SelectedRealApps() => AppsGrid.SelectedItems
        .OfType<ApplicationUninstallerEntry>().Where(x => x is not DemoApplicationEntry).ToArray();

    private void CleanupSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = SelectedRealApps();
        if (selected.Length == 0) { MessageBox.Show(this, AppLocalization.Choose("请先选择要扫描的应用。", "Select applications to scan first."), AppLocalization.Choose("扫描残留", "Scan leftovers")); return; }
        new CleanupWindow(_inventory, selected, false, _inventoryComplete) { Owner = this }.ShowDialog();
    }

    private void ScanOrphans_Click(object sender, RoutedEventArgs e) =>
        new CleanupWindow(_inventory, Array.Empty<ApplicationUninstallerEntry>(), true, _inventoryComplete) { Owner = this }.ShowDialog();

    private void Startup_Click(object sender, RoutedEventArgs e) => new StartupWindow { Owner = this }.ShowDialog();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (new SettingsWindow(_preferences) { Owner = this }.ShowDialog() == true)
        {
            QuietCheck.IsChecked = _preferences.PreferQuiet;
            AppsGrid_SelectionChanged(this, null);
            RefreshView();
        }
    }

    private async void Maintenance_Click(object sender, RoutedEventArgs e)
    {
        var selected = SelectedRealApps();
        if (selected.Length != 1) { MessageBox.Show(this, AppLocalization.Choose("请选择一个真实应用。", "Select one real application."), AppLocalization.Choose("应用维护", "Application maintenance")); return; }
        var window = new ApplicationMaintenanceWindow(selected[0]) { Owner = this };
        window.ShowDialog();
        if (window.RegistryRefreshRequired) await RefreshAfterMaintenanceAsync(() => LoadAppsAsync(preserveResults: true));
    }

    internal async Task<bool> RefreshAfterMaintenanceAsync(Func<Task<bool>> refresh)
    {
        // Never allow a failed discovery to make the pre-edit snapshot usable.
        InvalidateInventory();
        return await refresh();
    }

    private async void AdvancedFilter_Click(object sender, RoutedEventArgs e)
    {
        var window = new FilterWindow(_advancedList) { Owner = this };
        if (window.ShowDialog() == true)
        {
            var result = window.Result;
            await ApplyAdvancedFilterAsync(() => result, AppLocalization.Choose("无法应用筛选", "Could not apply filter"));
        }
    }

    private async void ClearAdvancedFilter_Click(object sender, RoutedEventArgs e) =>
        await ApplyAdvancedFilterAsync(() => null, AppLocalization.Choose("无法应用筛选", "Could not apply filter"));

    private async Task ApplyAdvancedFilterAsync(Func<UninstallList> load, string errorTitle)
    {
        if (_busy) return;
        var inventory = _inventory.ToArray();
        var previousStatus = StatusText.Text;
        SetBusy(true, AppLocalization.Choose("正在计算筛选结果…", "Calculating filter results…"));
        try
        {
            var result = await Task.Run(() =>
            {
                var list = load();
                var matches = list == null || list.Filters.Count == 0 ? null : ApplicationListService.FindMatches(list, inventory).ToHashSet();
                return (List: matches == null ? null : list, Matches: matches);
            });
            _advancedList = result.List;
            _advancedMatches = result.Matches;
            RefreshView();
            StatusText.Text = result.Matches == null ? AppLocalization.Choose("已清除高级筛选。", "Advanced filter cleared.") :
                string.Format(AppLocalization.Choose("高级筛选匹配 {0} 个应用。", "Advanced filter matches {0} applications."), result.Matches.Count);
        }
        catch (Exception ex)
        {
            StatusText.Text = previousStatus;
            MessageBox.Show(this, ex.Message, errorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SetBusy(false); }
    }

    private async void ImportList_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = AppLocalization.Choose("BCU 卸载列表 (*.bcul)|*.bcul|所有文件 (*.*)|*.*", "BCU uninstall list (*.bcul)|*.bcul|All files (*.*)|*.*"), CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        var fileName = dialog.FileName;
        await ApplyAdvancedFilterAsync(() => ApplicationListService.Import(fileName), AppLocalization.Choose("无法导入列表", "Could not import list"));
    }

    private void ExportList_Click(object sender, RoutedEventArgs e)
    {
        var entries = SelectedRealApps();
        if (entries.Length == 0) { MessageBox.Show(this, AppLocalization.Choose("请先选择要导出的应用。", "Select applications to export first."), AppLocalization.Choose("导出列表", "Export list")); return; }
        var dialog = new SaveFileDialog { Filter = AppLocalization.Choose("BCU 卸载列表 (*.bcul)|*.bcul", "BCU uninstall list (*.bcul)|*.bcul"), DefaultExt = ".bcul", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { ApplicationListService.ExportList(dialog.FileName, entries); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, AppLocalization.Choose("无法导出列表", "Could not export list"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = AppLocalization.Choose("JSON 报告 (*.json)|*.json|XML 报告 (*.xml)|*.xml", "JSON report (*.json)|*.json|XML report (*.xml)|*.xml"), DefaultExt = ".json", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { ApplicationListService.ExportReport(dialog.FileName, _inventory, dialog.FilterIndex == 1); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, AppLocalization.Choose("无法导出报告", "Could not export report"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Treemap_Click(object sender, RoutedEventArgs e)
    {
        var window = new TreemapWindow(_inventory) { Owner = this };
        if (window.ShowDialog() != true || window.SelectedEntry == null) return;
        if (!AppsGrid.Items.Contains(window.SelectedEntry))
        {
            MessageBox.Show(this, AppLocalization.Choose("该应用被当前筛选条件隐藏，请清除筛选后查看。", "This application is hidden by the current filter. Clear the filter to view it."), AppLocalization.Choose("磁盘占用图", "Disk usage map"));
            return;
        }
        AppsGrid.SelectedItem = window.SelectedEntry;
        AppsGrid.ScrollIntoView(window.SelectedEntry);
    }
}
