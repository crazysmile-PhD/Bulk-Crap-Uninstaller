using System;
using System.Linq;
using System.Windows;
using BCU.Wpf.Services;
using UninstallTools;

namespace BCU.Wpf;

public partial class MainWindow
{
    internal static bool CanForceUninstall(ApplicationUninstallerEntry entry) =>
        entry != null && entry is not DemoApplicationEntry && !entry.IsProtected && !entry.SystemComponent &&
        entry.UninstallerKind is not (UninstallerType.WindowsFeature or UninstallerType.WindowsUpdate);

    private async void ForceUninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = AppsGrid.SelectedItems.OfType<ApplicationUninstallerEntry>()
            .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var targets = selected.Where(CanForceUninstall).ToArray();
        if (targets.Length == 0) return;
        if (!_inventoryComplete || _inventory.Count == 0)
        {
            MessageBox.Show(this, AppLocalization.Text("CleanupNoInventory"),
                AppLocalization.Choose("无法强制卸载", "Cannot force uninstall"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        static string Names(ApplicationUninstallerEntry[] entries)
        {
            var names = string.Join(Environment.NewLine, entries.Take(15).Select(x => "• " + x.DisplayName));
            if (entries.Length > 15)
                names += Environment.NewLine + AppLocalization.Choose($"…以及其他 {entries.Length - 15} 个项目", $"…and {entries.Length - 15} more items");
            return names;
        }

        var message = AppLocalization.Choose(
            "强制卸载不会运行软件自带的卸载程序。接下来会扫描以下应用相关的文件、注册表和其他候选项；请逐项审查并选择要处理的项目。",
            "Force uninstall does not run the application's uninstaller. It will find possible files, registry entries and other traces for these applications; review and choose what to process.")
            + Environment.NewLine + Environment.NewLine + Names(targets);

        var excluded = selected.Where(x => !CanForceUninstall(x)).ToArray();
        if (excluded.Length > 0)
            message += Environment.NewLine + Environment.NewLine + AppLocalization.Choose(
                "以下示例、受保护或系统项目将跳过：", "These example, protected or system items will be skipped:")
                + Environment.NewLine + Names(excluded);

        if (targets.Any(x => x.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus or UninstallerType.StoreApp))
            message += Environment.NewLine + Environment.NewLine + AppLocalization.Choose(
                "Steam、Oculus 和商店应用应先通过官方客户端移除；此操作只能查找可能的残留，不能代替客户端卸载。",
                "Remove Steam, Oculus and Store applications through their official client first. This operation only finds possible traces and does not replace the client uninstall.");

        if (MessageBox.Show(this, message, AppLocalization.Choose("强制卸载", "Force uninstall"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var previousStatus = StatusText.Text;
        var refreshed = false;
        async System.Threading.Tasks.Task RefreshAfterForceChange()
        {
            refreshed = await RefreshAfterChangeCoreAsync(LoadAppsAsync);
        }
        var cleanup = new CleanupWindow(_inventory, targets, false, _inventoryComplete, RefreshAfterForceChange) { Owner = this };
        try
        {
            cleanup.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppLocalization.Choose("强制卸载失败", "Force uninstall failed"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (!cleanup.ChangesAttempted) StatusText.Text = previousStatus;
        }

        if (cleanup.ChangesAttempted)
            await OfferCleanupAsync(cleanup.ProcessedApplications.ToArray(), true, refreshed);
    }
}
