using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using BCU.Wpf.Services;
using Microsoft.Win32;

namespace BCU.Wpf;

public partial class MainWindow
{
    private async void ExportBatchScript_Click(object sender, RoutedEventArgs e) => await ExportScriptAsync(false);
    private async void ExportStoreScript_Click(object sender, RoutedEventArgs e) => await ExportScriptAsync(true);

    private async Task ExportScriptAsync(bool store)
    {
        if (_busy) return;
        var entries = SelectedRealApps();
        if (entries.Length == 0)
        {
            MessageBox.Show(this, AppLocalization.Choose("请先选择要导出的应用。", "Select applications to export first."));
            return;
        }
        var quiet = QuietCheck.IsChecked == true;
        ScriptExportPlan plan;
        SetBusy(true, AppLocalization.Choose("正在检查可导出的项目…", "Checking exportable items…"));
        try
        {
            plan = await Task.Run(() => store ? ScriptExportService.CreateStorePlan(entries) : ScriptExportService.CreateBatchPlan(entries, quiet));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppLocalization.Choose("无法生成脚本", "Could not create script"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally { SetBusy(false); }

        var text = new StringBuilder();
        text.AppendLine(store
            ? AppLocalization.Choose("脚本仅移除当前用户的商店应用，不处理预配包。", "The script removes Store applications only for the current user; provisioned packages are not affected.")
            : AppLocalization.Choose("脚本仅包含可直接执行的卸载程序及受限 MSI 命令。", "The script contains only direct executable uninstallers and restricted MSI commands."));
        text.AppendLine(AppLocalization.Choose("脚本不会自动运行；执行前请再次阅读内容。", "The script will not run automatically; review it before executing."));
        text.AppendLine().AppendLine(AppLocalization.Choose($"包含 {plan.Included.Count} 项：", $"Included ({plan.Included.Count}):"));
        foreach (var entry in plan.Included) text.Append("• ").AppendLine(entry.DisplayName);
        text.AppendLine().AppendLine(AppLocalization.Choose($"跳过 {plan.Skipped.Count} 项：", $"Skipped ({plan.Skipped.Count}):"));
        foreach (var item in plan.Skipped) text.Append("• ").Append(item.Entry?.DisplayName ?? "—").Append(": ").AppendLine(item.Reason);

        var preview = new Window { Title = AppLocalization.Choose("检查脚本导出", "Review script export"), Width = 720, Height = 540, MinWidth = 480, MinHeight = 320, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var layout = new DockPanel { Margin = new Thickness(14) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var cancel = new Button { Content = AppLocalization.Choose("取消", "Cancel"), IsCancel = true, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = AppLocalization.Choose("选择保存位置…", "Choose save location…"), IsEnabled = plan.Included.Count > 0, Padding = new Thickness(16, 7, 16, 7) };
        save.Click += (_, _) => preview.DialogResult = true;
        buttons.Children.Add(cancel); buttons.Children.Add(save); DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(new TextBox { Text = text.ToString(), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        preview.Content = layout;
        if (preview.ShowDialog() != true) return;
        var dialog = new SaveFileDialog
        {
            Filter = store ? "PowerShell (*.ps1)|*.ps1" : "Windows batch (*.cmd)|*.cmd",
            DefaultExt = store ? ".ps1" : ".cmd", AddExtension = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (store) ScriptExportService.WriteStore(dialog.FileName, plan);
            else ScriptExportService.WriteBatch(dialog.FileName, plan);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppLocalization.Choose("无法保存脚本", "Could not save script"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
