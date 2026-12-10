using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static BCU.Wpf.Services.WindowText;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BCU.Wpf;

/// <summary>Shows one application's registry values and interactive maintenance actions.</summary>
public sealed class ApplicationMaintenanceWindow : Window
{
    private readonly ApplicationUninstallerEntry _entry;
    private readonly Func<Task> _onInventoryChanged;
    private readonly DataGrid _values = new() { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBox _editor = new() { MinHeight = 55, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _backup = new() { Content = T("备份注册表", "Back up registry"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _deleteKey = new() { Content = T("备份并删除卸载注册表键…", "Back up and delete uninstall registry key…"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _save = new() { Content = T("备份并保存字符串", "Back up and save string"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _modify = new() { Content = T("修改 / 维护", "Modify / maintain"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _repair = new() { Content = T("MSI 修复", "Repair MSI"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 8, 0) };
    private bool _busy;
    public bool RegistryEntryDeleted { get; private set; }
    public bool RegistryRefreshRequired { get; private set; }

    public ApplicationMaintenanceWindow(ApplicationUninstallerEntry entry) : this(entry, null) { }

    public ApplicationMaintenanceWindow(ApplicationUninstallerEntry entry, Func<Task> onInventoryChanged)
    {
        _entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _onInventoryChanged = onInventoryChanged;
        Title = T("应用维护 — ", "Application maintenance — ") + entry.DisplayName; Width = 900; Height = 630; MinWidth = 650; MinHeight = 420;
        var root = new DockPanel { Margin = new Thickness(14) };
        var header = new TextBlock { Text = T("注册表键：", "Registry key: ") + (entry.RegistryPath ?? T("不可用", "Unavailable")), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        bottom.Children.Add(new TextBlock { Text = T("选中字符串值后编辑；其他类型仅供查看。", "Select a string value to edit; other types are read-only.") }); bottom.Children.Add(_editor);
        var actions = new WrapPanel(); actions.Children.Add(_backup); actions.Children.Add(_deleteKey); actions.Children.Add(_save); actions.Children.Add(_modify); actions.Children.Add(_repair); bottom.Children.Add(actions); bottom.Children.Add(_status);
        _values.Columns.Add(new DataGridTextColumn { Header = T("名称", "Name"), Binding = new System.Windows.Data.Binding(nameof(RegistryValueRow.Label)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _values.Columns.Add(new DataGridTextColumn { Header = T("类型", "Type"), Binding = new System.Windows.Data.Binding(nameof(RegistryValueRow.Kind)), Width = 120 });
        _values.Columns.Add(new DataGridTextColumn { Header = T("数据", "Data"), Binding = new System.Windows.Data.Binding(nameof(RegistryValueRow.Display)), Width = new DataGridLength(2, DataGridLengthUnitType.Star) });
        root.Children.Add(_values); Content = root;
        _values.SelectionChanged += (_, _) => { if (_values.SelectedItem is RegistryValueRow row) _editor.Text = row.Value as string ?? ""; UpdateButtons(); };
        _backup.Click += async (_, _) => await BackupAsync();
        _deleteKey.Click += async (_, _) => await DeleteRegistryEntryAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _modify.Click += async (_, _) => await MaintainAsync(false);
        _repair.Click += async (_, _) => await MaintainAsync(true);
        Loaded += (_, _) => LoadValues();
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
        UpdateButtons();
    }

    private async Task BackupAsync()
    {
        if (_busy || string.IsNullOrWhiteSpace(_entry.RegistryPath)) return;
        var dialog = new SaveFileDialog
        {
            Title = T("备份当前应用的注册表键", "Back up this application's registry key"),
            Filter = T("注册表文件 (*.reg)|*.reg", "Registry files (*.reg)|*.reg"),
            FileName = "registry-backup.reg",
            AddExtension = true,
            DefaultExt = ".reg",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                var directory = Path.GetDirectoryName(path) ?? throw new IOException(T("备份路径无效。", "The backup path is invalid."));
                var temporary = Path.Combine(directory, ".bcu-backup-" + Guid.NewGuid().ToString("N") + ".reg");
                try
                {
                    RegistryEditService.Export(_entry.RegistryPath, temporary);
                    File.Move(temporary, path, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
            });
            _status.Text = T("注册表备份已保存：", "Registry backup saved: ") + path;
            MessageBox.Show(this, _status.Text, T("备份完成", "Backup complete"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _status.Text = T("注册表备份失败：", "Registry backup failed: ") + ex.Message;
            MessageBox.Show(this, _status.Text, T("备份失败", "Backup failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SetBusy(false); }
    }

    private async Task DeleteRegistryEntryAsync()
    {
        if (_busy || RegistryRefreshRequired || !RegistryEditService.CanDeleteEntry(_entry)) return;
        var message = string.Format(T("确定删除此应用的卸载注册表键及所有子键吗？这不会卸载应用。将先备份完整键，操作后刷新应用列表。\n\n应用：{0}\n注册表键：{1}",
            "Delete this application's uninstall registry key and all subkeys? This does not uninstall the application. The entire key will be backed up first, and the application list refreshed afterward.\n\nApplication: {0}\nRegistry key: {1}"), _entry.DisplayName, _entry.RegistryPath);
        if (MessageBox.Show(this, message, T("确认删除注册表键", "Confirm registry key deletion"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        RegistryRefreshRequired = true;
        SetBusy(true);
        var succeeded = false;
        try
        {
            var backup = await Task.Run(() => RegistryEditService.DeleteEntry(_entry));
            RegistryEntryDeleted = true;
            succeeded = true;
            _values.ItemsSource = null;
            _editor.Clear();
            _status.Text = T("注册表键已删除。备份：", "Registry key deleted. Backup: ") + backup;
        }
        catch (Exception ex)
        {
            _status.Text = T("删除失败，请刷新应用列表后重试：", "Deletion failed. Refresh the application list before retrying: ") + ex.Message;
        }
        finally
        {
            await NotifyInventoryChangedAsync();
            SetBusy(false);
        }
        MessageBox.Show(this, _status.Text, succeeded ? T("删除完成", "Deletion complete") : T("删除失败", "Deletion failed"),
            MessageBoxButton.OK, succeeded ? MessageBoxImage.Information : MessageBoxImage.Error);
    }

    private void LoadValues()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_entry.RegistryPath)) { _status.Text = T("此应用没有注册表卸载键。", "This application has no uninstall registry key."); return; }
            using var key = _entry.OpenRegKey();
            if (key == null) { _status.Text = T("注册表键不存在或不可读取。", "The registry key is missing or unreadable."); return; }
            _values.ItemsSource = key.GetValueNames().Select(name => new RegistryValueRow(name, key.GetValueKind(name), key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames))).ToArray();
            _status.Text = T("修改前会自动备份整个键及其子键。", "The entire key and its subkeys are backed up before editing.");
        }
        catch (Exception ex) { _status.Text = T("读取失败：", "Read failed: ") + ex.Message; }
        UpdateButtons();
    }

    private async Task SaveAsync()
    {
        if (_busy || RegistryRefreshRequired || _values.SelectedItem is not RegistryValueRow row || row.Value is not string || row.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) return;
        if (_entry.IsProtected || !_entry.IsValid) { MessageBox.Show(this, T("受保护或无效的应用不能编辑。", "Protected or invalid applications cannot be edited.")); return; }
        var newValue = _editor.Text;
        if (MessageBox.Show(this, string.Format(T("确定修改此值吗？将先备份整个注册表键。\n\n{0}\n{1}", "Change this value? The entire registry key will be backed up first.\n\n{0}\n{1}"), _entry.RegistryPath, row.Label), T("确认修改", "Confirm edit"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        SetBusy(true);
        Exception error = null;
        try
        {
            var path = await SaveAndInvalidateAsync(() => Task.Run(() => RegistryEditService.Save(_entry, row, newValue)));
            LoadValues();
            _status.Text = T("已保存注册表。备份：", "Registry saved. Backup: ") + path;
        }
        catch (Exception ex)
        {
            error = ex;
            _status.Text = T("保存未能确认；应用列表需要刷新。", "Save could not be confirmed; the application list needs refreshing.");
        }
        finally
        {
            SetBusy(false);
        }
        if (error != null) MessageBox.Show(this, error.Message, T("保存失败", "Save failed"), MessageBoxButton.OK, MessageBoxImage.Error);
    }

    internal async Task<string> SaveAndInvalidateAsync(Func<Task<string>> save)
    {
        // A failed write can still have changed the registry. Invalidate before
        // attempting it, just as for deletion, so no stale command can run.
        RegistryRefreshRequired = true;
        UpdateButtons();
        try { return await save(); }
        finally { await NotifyInventoryChangedAsync(); }
    }

    private async Task MaintainAsync(bool repair)
    {
        if (_busy || RegistryRefreshRequired || _entry.IsProtected || !_entry.IsValid) return;
        var isMsi = _entry.UninstallerKind == UninstallerType.Msiexec && _entry.BundleProviderKey != Guid.Empty;
        if (repair && !isMsi) return;
        if (!repair && !isMsi && string.IsNullOrWhiteSpace(_entry.ModifyPath)) return;
        var action = repair ? T("修复", "Repair") : T("修改 / 维护", "Modify / maintain");
        if (MessageBox.Show(this, string.Format(T("确定启动 {0} 的{1}程序吗？\n操作由安装程序执行。", "Start {1} for {0}?\nThe installer will perform the operation."), _entry.DisplayName, action), T("确认操作", "Confirm"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        // A failed or cancelled installer may already have changed registration.
        RegistryRefreshRequired = true;
        SetBusy(true); _status.Text = T("正在等待安装程序…", "Waiting for the installer…");
        try
        {
            var code = await Task.Run(() =>
            {
                if (!isMsi) return _entry.Modify(false);
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { UseShellExecute = false };
                start.ArgumentList.Add(repair ? "/f" : "/i"); start.ArgumentList.Add(_entry.BundleProviderKey.ToString("B"));
                using var process = Process.Start(start) ?? throw new InvalidOperationException(T("无法启动 Windows Installer。", "Could not start Windows Installer."));
                process.WaitForExit(); return process.ExitCode;
            });
            _status.Text = string.Format(T("安装程序已退出，返回代码：{0}。", "Installer exited with code {0}."), code) + (code == 3010 ? T(" 需要重新启动。", " Restart required.") : "");
        }
        catch (Exception ex) { _status.Text = T("启动或执行失败：", "Start or execution failed: ") + ex.Message; }
        finally
        {
            _values.ItemsSource = null;
            _editor.Clear();
            await NotifyInventoryChangedAsync();
            _status.Text += T(" 请关闭并重新打开维护窗口，以查看最新资料。", " Close and reopen maintenance to view the latest values.");
            SetBusy(false);
        }
    }

    private async Task NotifyInventoryChangedAsync()
    {
        if (_onInventoryChanged == null) return;
        try { await _onInventoryChanged(); }
        catch (Exception ex)
        {
            _status.Text += T(" 应用列表刷新失败：", " Application list refresh failed: ") + ex.Message;
        }
    }

    private void SetBusy(bool busy) { _busy = busy; _values.IsEnabled = !busy; _editor.IsEnabled = !busy; UpdateButtons(); }
    private void UpdateButtons()
    {
        var allowed = !_busy && !RegistryRefreshRequired && _entry.IsValid && !_entry.IsProtected;
        _deleteKey.IsEnabled = !_busy && !RegistryRefreshRequired && RegistryEditService.CanDeleteEntry(_entry);
        _backup.IsEnabled = !_busy && !RegistryRefreshRequired && !RegistryEntryDeleted && !string.IsNullOrWhiteSpace(_entry.RegistryPath);
        _save.IsEnabled = allowed && _values.SelectedItem is RegistryValueRow { Value: string, Kind: RegistryValueKind.String or RegistryValueKind.ExpandString };
        var msi = _entry.UninstallerKind == UninstallerType.Msiexec && _entry.BundleProviderKey != Guid.Empty;
        _modify.IsEnabled = allowed && (msi || !string.IsNullOrWhiteSpace(_entry.ModifyPath)); _repair.IsEnabled = allowed && msi;
    }
}

internal sealed record RegistryValueRow(string Name, RegistryValueKind Kind, object Value)
{
    public string Label => Name.Length == 0 ? T("(默认)", "(Default)") : Name;
    public string Display => Value switch { byte[] bytes => Convert.ToHexString(bytes), string[] strings => string.Join("; ", strings), _ => Value?.ToString() ?? "" };
}

internal static class RegistryEditService
{
    // Only the concrete uninstall key discovered for this registered application is eligible.
    internal static bool CanDeleteEntry(ApplicationUninstallerEntry entry) => TryGetDeleteTarget(entry, out _, out _, out _);

    private static bool TryGetDeleteTarget(ApplicationUninstallerEntry entry, out RegistryHive hive, out string parent, out string leaf)
    {
        hive = default; parent = null; leaf = null;
        if (entry == null || !entry.IsRegistered || entry.IsProtected || entry.SystemComponent ||
            string.IsNullOrWhiteSpace(entry.RegistryPath) || string.IsNullOrWhiteSpace(entry.RegistryKeyName)) return false;
        var parts = entry.RegistryPath.Split('\\');
        if (parts.Any(string.IsNullOrWhiteSpace) || parts.Any(x => x != x.Trim())) return false;
        if (parts[0].Equals("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)) hive = RegistryHive.LocalMachine;
        else if (parts[0].Equals("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase)) hive = RegistryHive.CurrentUser;
        else return false;
        var direct = new[] { "SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "Uninstall" };
        var wow = new[] { "SOFTWARE", "Wow6432Node", "Microsoft", "Windows", "CurrentVersion", "Uninstall" };
        var actualParent = parts.Skip(1).Take(parts.Length - 2).ToArray();
        if (!actualParent.SequenceEqual(direct, StringComparer.OrdinalIgnoreCase) &&
            !actualParent.SequenceEqual(wow, StringComparer.OrdinalIgnoreCase)) return false;
        leaf = parts[^1];
        if (!leaf.Equals(entry.RegistryKeyName, StringComparison.OrdinalIgnoreCase) || leaf is "." or "..") return false;
        parent = string.Join("\\", actualParent);
        return true;
    }

    internal static string DeleteEntry(ApplicationUninstallerEntry entry)
    {
        if (!TryGetDeleteTarget(entry, out var hive, out var parentPath, out var leaf))
            throw new InvalidOperationException(T("目标不是可安全验证的应用卸载键。", "The target is not a verifiable application uninstall key."));
        var registryPath = entry.RegistryPath;
        var expectedName = entry.DisplayName;
        var view = Environment.Is64BitProcess ? RegistryView.Registry64 : RegistryView.Registry32;
        var backup = Path.Combine(BackupDirectory.CreateRoot(), "Registry-" + Guid.NewGuid().ToString("N") + ".reg");
        var check = Path.Combine(Path.GetDirectoryName(backup)!, ".check-" + Guid.NewGuid().ToString("N") + ".reg");
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var parent = root.OpenSubKey(parentPath, writable: true) ?? throw new IOException(T("无法写入卸载键的父键。", "The uninstall key's parent is not writable."));
            VerifyTarget(parent, leaf, entry, registryPath, expectedName);
            Export(registryPath, backup);
            VerifyTarget(parent, leaf, entry, registryPath, expectedName);
            Export(registryPath, check);
            if (!FilesEqual(backup, check))
                throw new InvalidOperationException(T("注册表键在备份后发生变化；未删除。", "The registry key changed after backup; nothing was deleted."));
            VerifyTarget(parent, leaf, entry, registryPath, expectedName);
            File.Delete(check);
            parent.DeleteSubKeyTree(leaf, throwOnMissingSubKey: true);
            return backup;
        }
        catch (Exception ex)
        {
            throw new IOException(ex.Message + (File.Exists(backup) ? T(" 备份：", " Backup: ") + backup : ""), ex);
        }
        finally
        {
            try { if (File.Exists(check)) File.Delete(check); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void VerifyTarget(RegistryKey parent, string leaf, ApplicationUninstallerEntry entry, string expectedPath, string expectedName)
    {
        if (!TryGetDeleteTarget(entry, out _, out _, out _) ||
            !string.Equals(entry.RegistryPath, expectedPath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(entry.DisplayName, expectedName, StringComparison.Ordinal))
            throw new InvalidOperationException(T("应用状态已改变；未删除。", "The application state changed; nothing was deleted."));
        using var key = parent.OpenSubKey(leaf) ?? throw new IOException(T("注册表键不存在；请刷新。", "The registry key no longer exists; refresh the list."));
        var name = key.GetValue("DisplayName") as string;
        if (string.IsNullOrWhiteSpace(name) || !string.Equals(name, expectedName, StringComparison.Ordinal))
            throw new InvalidOperationException(T("注册表项名称已变化或无法验证；未删除。", "The registry entry name changed or cannot be verified; nothing was deleted."));
        if (Convert.ToInt32(key.GetValue("NoRemove", 0)) != 0 || Convert.ToInt32(key.GetValue("SystemComponent", 0)) != 0)
            throw new InvalidOperationException(T("该应用现已受保护或属于系统组件；未删除。", "The application is protected or is a system component; nothing was deleted."));
    }

    private static bool FilesEqual(string first, string second)
    {
        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        if (a.Length != b.Length) return false;
        var left = new byte[8192]; var right = new byte[8192];
        int count;
        while ((count = a.Read(left, 0, left.Length)) != 0)
        {
            if (b.Read(right, 0, count) != count || !left.AsSpan(0, count).SequenceEqual(right.AsSpan(0, count))) return false;
        }
        return true;
    }

    public static string Save(ApplicationUninstallerEntry entry, RegistryValueRow row, string value)
    {
        if (entry.IsProtected || !entry.IsValid || string.IsNullOrWhiteSpace(entry.RegistryPath) || row.Value is not string old || row.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) throw new InvalidOperationException(T("此值不可编辑。", "This value cannot be edited."));
        var backupDir = BackupDirectory.CreateRoot();
        var backup = Path.Combine(backupDir, "Registry-" + Guid.NewGuid().ToString("N") + ".reg");
        Export(entry.RegistryPath, backup);
        using var key = RegistryTools.OpenRegistryKey(entry.RegistryPath, true) ?? throw new IOException(T("注册表键不可写；备份位于 ", "The registry key is not writable; backup: ") + backup);
        if (!key.GetValueNames().Contains(row.Name, StringComparer.OrdinalIgnoreCase) || key.GetValueKind(row.Name) != row.Kind || !Equals(key.GetValue(row.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), old))
            throw new InvalidOperationException(T("注册表值已改变，请刷新后重试。备份位于 ", "The registry value changed; refresh and try again. Backup: ") + backup);
        key.SetValue(row.Name, value, row.Kind);
        return backup;
    }

    public static void Export(string registryPath, string backup)
    {
        var keyPath = ShortRoot(registryPath);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe")) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("export"); start.ArgumentList.Add(keyPath); start.ArgumentList.Add(backup);
        start.ArgumentList.Add(Environment.Is64BitProcess ? "/reg:64" : "/reg:32");
        using (var process = Process.Start(start) ?? throw new IOException(T("无法启动注册表备份。", "Could not start registry backup.")))
        {
            process.WaitForExit();
            if (process.ExitCode != 0 || !File.Exists(backup) || new FileInfo(backup).Length == 0) throw new IOException(T("注册表备份失败；未修改任何值。返回代码：", "Registry backup failed; nothing was changed. Exit code: ") + process.ExitCode);
        }
    }

    private static string ShortRoot(string path)
    {
        var split = path.IndexOf('\\');
        if (split < 1) throw new ArgumentException(T("注册表路径无效。", "Invalid registry path."), nameof(path));
        var root = path.Substring(0, split).ToUpperInvariant() switch
        {
            "HKEY_LOCAL_MACHINE" or "HKLM" => "HKLM", "HKEY_CURRENT_USER" or "HKCU" => "HKCU",
            "HKEY_CLASSES_ROOT" or "HKCR" => "HKCR", "HKEY_USERS" or "HKU" => "HKU", "HKEY_CURRENT_CONFIG" or "HKCC" => "HKCC",
            _ => throw new ArgumentException(T("不支持的注册表根路径。", "Unsupported registry root."), nameof(path))
        };
        return root + path.Substring(split);
    }
}

internal static class BackupDirectory
{
    public static string CreateRoot()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) throw new IOException(T("无法确定备份目录；操作已取消。", "The backup directory is unavailable; operation cancelled."));
        var path = Path.Combine(local, "BCUninstaller", "Backups");
        Directory.CreateDirectory(path);
        return path;
    }
}
