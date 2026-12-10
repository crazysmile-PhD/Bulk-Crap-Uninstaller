using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static BCU.Wpf.Services.WindowText;
using UninstallTools.Startup;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Browser;
using UninstallTools.Startup.Service;

namespace BCU.Wpf;

/// <summary>Lists Windows startup sources and changes one selected entry at a time.</summary>
public sealed class StartupWindow : Window
{
    private readonly DataGrid _grid = new() { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, Margin = new Thickness(8) };
    private readonly TextBlock _status = new() { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    private readonly Button _refresh = new() { Content = T("刷新", "Refresh"), Margin = new Thickness(4), Padding = new Thickness(12, 6, 12, 6) };
    private readonly Button _toggle = new() { Content = T("启用 / 停用", "Enable / Disable"), Margin = new Thickness(4), Padding = new Thickness(12, 6, 12, 6) };
    private readonly Button _delete = new() { Content = T("删除", "Delete"), Margin = new Thickness(4), Padding = new Thickness(12, 6, 12, 6) };
    private bool _busy;

    public StartupWindow()
    {
        Title = T("启动项管理", "Startup items"); Width = 1050; Height = 650; MinWidth = 720; MinHeight = 400;
        var root = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4) };
        buttons.Children.Add(_refresh); buttons.Children.Add(_toggle); buttons.Children.Add(_delete);
        DockPanel.SetDock(buttons, Dock.Top); root.Children.Add(buttons);
        DockPanel.SetDock(_status, Dock.Bottom); root.Children.Add(_status);
        _grid.Columns.Add(new DataGridTextColumn { Header = T("名称", "Name"), Binding = new System.Windows.Data.Binding(nameof(StartupRow.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.Columns.Add(new DataGridTextColumn { Header = T("来源", "Source"), Binding = new System.Windows.Data.Binding(nameof(StartupRow.Source)), Width = 160 });
        _grid.Columns.Add(new DataGridTextColumn { Header = T("状态", "Status"), Binding = new System.Windows.Data.Binding(nameof(StartupRow.State)), Width = 90 });
        _grid.Columns.Add(new DataGridTextColumn { Header = T("命令", "Command"), Binding = new System.Windows.Data.Binding(nameof(StartupRow.Command)), Width = new DataGridLength(2, DataGridLengthUnitType.Star) });
        root.Children.Add(_grid); Content = root;
        Loaded += async (_, _) => await LoadAsync();
        _refresh.Click += async (_, _) => await LoadAsync();
        _toggle.Click += async (_, _) => await ChangeAsync(false);
        _delete.Click += async (_, _) => await ChangeAsync(true);
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
    }

    private async Task LoadAsync()
    {
        if (_busy) return;
        SetBusy(true); _status.Text = T("正在读取启动项…", "Loading startup items…");
        try
        {
            var result = await Task.Run(() =>
            {
                var rows = new List<StartupRow>(); var errors = new ConcurrentQueue<string>();
                foreach (var source in StartupManager.CreateDefaultSources())
                {
                    try
                    {
                        foreach (var entry in source.GetEntries(ex => errors.Enqueue($"{source.Name}: {ex.Message}")))
                        {
                            try { rows.Add(new StartupRow(entry, source.Name, entry.Disabled)); }
                            catch (Exception ex) { errors.Enqueue($"{source.Name}: {ex.Message}"); }
                        }
                    }
                    catch (Exception ex) { errors.Enqueue($"{source.Name}: {ex.Message}"); }
                }
                return (rows, errors);
            });
            _grid.ItemsSource = result.rows.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _status.Text = string.Format(T("{0} 个项目", "{0} items"), result.rows.Count) + (result.errors.Count == 0 ? "" : T("；部分来源读取失败：", "; some sources failed: ") + string.Join("；", result.errors));
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { SetBusy(false); }
    }

    private async Task ChangeAsync(bool delete)
    {
        if (_busy || _grid.SelectedItem is not StartupRow row) return;
        var operation = delete ? T("删除", "Delete") : row.Disabled ? T("启用", "Enable") : T("停用", "Disable");
        var note = row.Entry is ServiceEntry ? T("\n服务启用时会设为自动启动；服务注册表备份不保证能完整恢复已删除服务。", "\nEnabling a service sets it to automatic start; the registry backup may not fully restore a deleted service.") : "";
        if (MessageBox.Show(this, string.Format(T("确定{0}此启动项吗？\n{1}\n{2}{3}", "{0} this startup item?\n{1}\n{2}{3}"), operation, row.Name, row.Command, note), T("确认操作", "Confirm"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        SetBusy(true);
        try
        {
            string backup = null;
            await Task.Run(() =>
            {
                if (!row.Entry.StillExists()) throw new InvalidOperationException(T("启动项已不存在，请刷新列表。", "The startup item no longer exists; refresh the list."));
                if (row.Entry.Disabled != row.Disabled) throw new InvalidOperationException(T("启动项状态已改变，请刷新列表。", "The startup item changed; refresh the list."));
                if (delete)
                {
                    backup = Path.Combine(BackupDirectory.CreateRoot(), "Startup-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(backup);
                    switch (row.Entry)
                    {
                        case StartupEntry { IsRegKey: true } normal:
                            RegistryEditService.Export(normal.ParentLongName, Path.Combine(backup, "startup.reg"));
                            break;
                        case BrowserHelperEntry browser:
                            RegistryEditService.Export(Path.Combine(browser.GetRealParentPath(), browser.EntryLongName), Path.Combine(backup, "browser.reg"));
                            break;
                        case ServiceEntry service:
                            RegistryEditService.Export(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + service.ProgramName, Path.Combine(backup, "service.reg"));
                            break;
                        default:
                            row.Entry.CreateBackup(backup);
                            break;
                    }
                    if (!Directory.EnumerateFiles(backup).Any(path => new FileInfo(path).Length > 0)) throw new IOException(T("未能创建备份，删除已取消。", "Could not create a backup; deletion was cancelled."));
                    row.Entry.Delete();
                }
                else row.Entry.Disabled = !row.Disabled;
            });
            MessageBox.Show(this, backup == null ? T("操作已完成。", "Operation completed.") : T("操作已完成。备份位置：\n", "Operation completed. Backup location:\n") + backup, T("启动项管理", "Startup items"));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, T("操作失败", "Operation failed"), MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { SetBusy(false); }
        await LoadAsync();
    }

    private void SetBusy(bool value)
    {
        _busy = value; _refresh.IsEnabled = !value; _toggle.IsEnabled = !value; _delete.IsEnabled = !value; _grid.IsEnabled = !value;
    }

    private sealed record StartupRow(StartupEntryBase Entry, string Source, bool Disabled)
    {
        public string Name => Entry.ProgramName ?? "";
        public string Command => Entry.Command ?? "";
        public string State => Disabled ? T("已停用", "Disabled") : T("已启用", "Enabled");
    }
}
