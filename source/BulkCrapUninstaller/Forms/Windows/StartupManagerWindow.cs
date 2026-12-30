#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.Tools;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Tools;
using UninstallTools.Startup;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstaller.Forms;

internal sealed partial class StartupManagerWindow : Form
{
    private static readonly ComponentResourceManager TextResources = new(typeof(StartupManagerWindow));
    private readonly CancellationTokenSource _lifetime = new();
    private StartupListData? _data;
    private bool _loading;
    private readonly Action<string> _reportError;
    internal IReadOnlyList<StartupEntryBase>? CurrentItems => _loading ? null : _data?.Items;
    private readonly IReadOnlyList<StartupDiscoverySource> _sources;

    private static string GetText(string key) => TextResources.GetString(key, CultureInfo.CurrentUICulture)
        ?? throw new InvalidOperationException($"Missing startup manager text: {key}");

    internal StartupManagerWindow(IReadOnlyList<StartupDiscoverySource>? sources = null, Action<string>? reportError = null)
    {
        _sources = sources ?? StartupManager.CreateDefaultSources();
        _reportError = reportError ?? (message => PremadeDialogs.GenericError(message));
        ActivityHistory.Current.Record(ReportActivity.StartupManager);
        InitializeComponent();
        Icon = Properties.Resources.Icon_Logo;
        comboBoxFilter.SelectedIndex = 0;
        var program = Column("columnHeader1.Text", 195, entry => entry.ProgramName);
        program.ImageIndexFor = entry => _data?.ImageIndex(entry) ?? -1;
        Column("columnHeader5.Text", 115, StatusText);
        Column("columnHeader2.Text", 165, entry => _data?.Publisher(entry));
        Column("columnHeader3.Text", 144, entry => entry.ParentShortName);
        Column("columnHeader4.Text", 332, entry => entry.Command);
        listView1.Rows.Primary = program;
        RefreshSelection();
        listView1.FormatRow = (entry, item) =>
            item.ForeColor = entry.Disabled ? SystemColors.GrayText : SystemColors.ControlText;
    }

    internal static string StatusText(StartupEntryBase entry) => entry is ServiceEntry service
        ? ModeText(service.Mode) : (!entry.Disabled).ToYesNo();

    private static string ModeText(StartMode mode) => mode switch
    {
        StartMode.Automatic => GetText("ServiceAutomatic"),
        StartMode.Manual => GetText("ServiceManual"),
        StartMode.Disabled => GetText("ServiceDisabled"),
        _ => mode.ToString()
    };

    private IReadOnlyList<StartupEntryBase> Selection => CurrentItems == null ? [] : listView1.SelectedObjects;

    internal static IReadOnlyList<StartupEntryBase>? ShowManagerDialog(Form owner)
    {
        using var window = new StartupManagerWindow { StartPosition = FormStartPosition.CenterParent, Icon = owner.Icon };
        window.ShowDialog(owner);
        return window.CurrentItems;
    }

    internal static StartupManagerWindow ShowManagerWindow() => new();

    private async void ReloadItems(object? sender, EventArgs e) => await ReloadAsync().ConfigureAwait(true);

    internal async Task ReloadAsync()
    {
        if (_loading || IsDisposed) return;
        _loading = true;
        var cancellation = _lifetime.Token;
        buttonRefresh.Enabled = listView1.Enabled = false;
        // The previous inventory is no longer authoritative, even if a provider fails.
        ClearItems();
        string? failure = null;
        RefreshSelection();
        listView1.EmptyListMsg = GetText("StartupManager_Loading");
        try
        {
            var next = await Task.Run(() => StartupListData.Read(_sources, cancellation),
                cancellation).ConfigureAwait(true);
            if (IsDisposed || Disposing || cancellation.IsCancellationRequested)
            {
                next.Dispose();
                return;
            }
            _data = next;
            listView1.RowImages = next.Images;
            UpdateList();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) when (StartupManager.IsAccessFailure(ex))
        {
            if (IsDisposed || Disposing) return;
            ClearItems();
            failure = ex.Message;
            _reportError(failure);
        }
        finally
        {
            _loading = false;
            if (!IsDisposed && !Disposing)
            {
                buttonRefresh.Enabled = true;
                listView1.Enabled = _data != null;
                RefreshSelection();
                listView1.EmptyListMsg = failure;
            }
        }
    }

    private void ClearItems()
    {
        listView1.SetObjects([]);
        listView1.RowImages = null;
        _data?.Dispose();
        _data = null;
    }

    private void UpdateList()
    {
        if (_data == null) return;
        listView1.SetObjects(comboBoxFilter.SelectedIndex switch
        {
            1 => _data.Items.OfType<StartupEntry>(),
            2 => _data.Items.OfType<TaskEntry>(),
            3 => _data.Items.OfType<ServiceEntry>(),
            _ => _data.Items
        }, true);
        RefreshSelection();
    }

    private void comboBoxFilter_SelectedIndexChanged(object? sender, EventArgs e) => UpdateList();

    private void SelectionChanged(object? sender, EventArgs e) => RefreshSelection();

    private void RefreshSelection()
    {
        var items = Selection;
        buttonExport.Enabled = !_loading && items.Count > 0;
        _open.Enabled = buttonExport.Enabled && items.Any(item => WindowsCommands.IsDrivePath(item.CommandFilePath));
        var mutable = !_loading && CanEdit(items, Properties.Settings.Default.AdvancedSimulate);
        _enable.Enabled = _enableMenu.Enabled = mutable && items.Any(item => item.Disabled);
        _disable.Enabled = _disableMenu.Enabled = mutable && items.Any(item => !item.Disabled);
    }

    private void contextMenuStrip1_Opening(object? sender, CancelEventArgs e)
    {
        var items = Selection;
        e.Cancel = _loading || items.Count == 0;
        if (e.Cancel) return;
        var normal = items.OfType<StartupEntry>().ToArray();
        var mutable = CanEdit(items, Properties.Settings.Default.AdvancedSimulate);
        _serviceModes.Visible = items.All(item => item is ServiceEntry);
        _serviceModes.Enabled = mutable;
        foreach (ToolStripMenuItem choice in _serviceModes.DropDownItems)
            choice.Checked = items.All(item => item is ServiceEntry service && service.Mode == (StartMode)choice.Tag!);
        RefreshSelection();
        deleteToolStripMenuItem.Enabled = mutable;
        runForAllUsersToolStripMenuItem.Enabled = mutable && normal.Length == items.Count;
        runForAllUsersToolStripMenuItem.CheckState = CombinedState(normal.Select(item => item.AllUsers));
        moveToRegistryToolStripMenuItem.Enabled = mutable && normal.Length == items.Count && normal.All(item => !item.IsRegKey);
    }

    internal static bool CanEdit(IReadOnlyList<StartupEntryBase> items, bool simulate) =>
        !simulate && items.Count > 0 && items.All(item => item.CanModify);

    internal static CheckState CombinedState(IEnumerable<bool> states)
    {
        bool? first = null;
        foreach (var state in states)
        {
            first ??= state;
            if (first != state) return CheckState.Indeterminate;
        }
        return first == true ? CheckState.Checked : CheckState.Unchecked;
    }

    private static bool TryAction(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (StartupManager.IsAccessFailure(ex))
        {
            PremadeDialogs.GenericError(ex.Message);
            return false;
        }
    }

    private void ChangeSelection(Action<StartupEntryBase> action)
    {
        var items = Selection;
        if (_loading || !CanEdit(items, Properties.Settings.Default.AdvancedSimulate)) return;
        foreach (var item in items)
            if (!TryAction(() => action(item)))
            {
                // A failed move can have been interrupted by a concurrent change.
                ReloadItems(this, EventArgs.Empty);
                return;
            }
        UpdateList();
    }

    private void EnableSelection(object? sender, EventArgs e) =>
        ChangeSelection(static item => { if (item.Disabled) item.Disabled = false; });

    private void DisableSelection(object? sender, EventArgs e) =>
        ChangeSelection(static item => { if (!item.Disabled) item.Disabled = true; });

    private void runForAllUsersToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        var allUsers = !Selection.OfType<StartupEntry>().All(item => item.AllUsers);
        ChangeSelection(item => { if (item is StartupEntry normal) normal.AllUsers = allUsers; });
    }

    private void moveToRegistryToolStripMenuItem_Click(object? sender, EventArgs e) =>
        ChangeSelection(item => { if (item is StartupEntry { IsRegKey: false } normal) StartupEntryManager.MoveToRegistry(normal); });

    private void deleteToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        var items = Selection;
        if (_loading || !CanEdit(items, Properties.Settings.Default.AdvancedSimulate)) return;
        var names = string.Join(Environment.NewLine, items.Select(x => $"{x.ProgramName} · {x.ParentShortName} · {x.CommandFilePath}"));
        var confirmation = new CmbBasicSettings(GetText("StartupManager_Message_Delete_Title"),
            GetText("StartupManager_Message_Delete_Header"),
            GetText("StartupManager_Message_Delete_Details") + Environment.NewLine + names,
            SystemIcons.Warning, Buttons.ButtonRemove, Buttons.ButtonCancel);
        if (CustomMessageBox.ShowDialog(this, confirmation) != CustomMessageBox.PressedButton.Middle) return;
        foreach (var item in items)
            if (!TryAction(item.Delete)) break;
        ReloadItems(sender, e);
    }

    private void openFileLocationToolStripMenuItem_Click(object? sender, EventArgs e) =>
        InventoryFolders.Open(Selection.Select(item => item.CommandFilePath), selectFile: true);

    private void openLinkLocationToolStripMenuItem_Click(object? sender, EventArgs e) =>
        TryAction(() => StartupManager.OpenStartupEntryLocations(Selection));

    private void copyToClipboardToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        var items = Selection;
        if (items.Count > 0 && _data is { } data)
            TryAction(() => Clipboard.SetText(string.Join(Environment.NewLine, items.Select(data.Export))));
    }

    private void buttonExport_Click(object? sender, EventArgs e)
    {
        if (Selection.Count > 0) exportDialog.ShowDialog(this);
    }

    private void saveFileDialog1_FileOk(object? sender, CancelEventArgs e)
    {
        var items = Selection;
        e.Cancel = items.Count == 0 || _data is not { } data || !TryAction(() => LocalFile.Replace(exportDialog.FileName, stream =>
        {
            using var output = new StreamWriter(stream, leaveOpen: true);
            foreach (var item in items) output.WriteLine(data.Export(item));
        }));
    }

    private void createBackupToolStripMenuItem_Click(object? sender, EventArgs e)
    {
        if (Selection.Count == 0) return;
        if (folderBrowserDialog.ShowDialog(this) != DialogResult.OK || !Directory.Exists(folderBrowserDialog.SelectedPath)) return;
        var folder = folderBrowserDialog.SelectedPath;
        foreach (var item in Selection)
            if (!TryAction(() => item.CreateBackup(folder))) return;
        InventoryFolders.Open([folder]);
    }
}
