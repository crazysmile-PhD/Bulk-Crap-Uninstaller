using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using BCU.Wpf.Services;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BCU.Wpf;

public partial class CleanupWindow : Window
{
    private readonly IReadOnlyCollection<ApplicationUninstallerEntry> _inventory;
    private readonly IReadOnlyCollection<ApplicationUninstallerEntry> _targets;
    private readonly bool _scanOrphans;
    private readonly bool _inventoryComplete;
    private readonly Func<Task> _onInventoryChanged;
    private List<CleanupRow> _rows = new();
    private bool _busy;
    private bool _scanComplete;
    private readonly CleanupOutcome _outcome;

    public bool ChangesAttempted => _outcome.ChangesAttempted;
    public bool InventoryRefreshRequired => ChangesAttempted;
    public IReadOnlyCollection<ApplicationUninstallerEntry> ProcessedApplications => _outcome.ProcessedApplications;

    public CleanupWindow(IReadOnlyCollection<ApplicationUninstallerEntry> inventory,
        IReadOnlyCollection<ApplicationUninstallerEntry> targets, bool scanOrphans, bool inventoryComplete)
        : this(inventory, targets, scanOrphans, inventoryComplete, null) { }

    public CleanupWindow(IReadOnlyCollection<ApplicationUninstallerEntry> inventory,
        IReadOnlyCollection<ApplicationUninstallerEntry> targets, bool scanOrphans, bool inventoryComplete,
        Func<Task> onInventoryChanged)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(targets);
        _inventory = inventory.Where(x => x != null && x is not DemoApplicationEntry).ToArray();
        _targets = targets.Where(x => x != null && x is not DemoApplicationEntry).ToArray();
        _outcome = new CleanupOutcome(_targets);
        _scanOrphans = scanOrphans;
        _inventoryComplete = inventoryComplete;
        _onInventoryChanged = onInventoryChanged;
        InitializeComponent();
        Title = AppLocalization.Text(scanOrphans ? "OrphanTitle" : "CleanupTitle");
        IntroText.Text = scanOrphans
            ? AppLocalization.Text("OrphanIntro")
            : AppLocalization.Text("CleanupIntro");
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_inventoryComplete || _inventory.Count == 0)
        {
            StatusText.Text = AppLocalization.Text("CleanupNoInventory");
            return;
        }
        if (!_scanOrphans && _targets.Count == 0)
        {
            StatusText.Text = AppLocalization.Text("CleanupNoTargets");
            return;
        }
        SetBusy(true, AppLocalization.Text("CleanupScanning"));
        try
        {
            var warnings = new List<string>();
            IProgress<string> progress = new Progress<string>(message => { if (_busy) StatusText.Text = message; });
            var result = await Task.Run(() =>
            {
                var items = _scanOrphans
                    ? JunkManager.FindProgramFilesJunk(_inventory.ToList(), Array.Empty<string>(), error => warnings.Add(error.Message))
                    : JunkManager.FindJunk(_targets, _inventory.ToList(), report =>
                        progress.Report(report.Inner?.Message ?? report.Message),
                        UninstallToolsGlobalConfig.CaptureProgramFileRoots(Array.Empty<string>()),
                        error => warnings.Add(error.Message));
                return items.ToList();
            });
            ApplyScanResult(result, warnings);
        }
        catch (Exception ex)
        {
            StatusText.Text = AppLocalization.Text("CleanupScanFailed") + ex.Message;
        }
        finally { SetBusy(false); }
    }

    internal void ApplyScanResult(IReadOnlyList<IJunkResult> results, IReadOnlyCollection<string> warnings)
    {
        _scanComplete = warnings.Count == 0;
        _rows = results.Select(x => new CleanupRow(x)).ToList();
        ResultsGrid.ItemsSource = _rows;
        var warningText = warnings.Count > 0 ? AppLocalization.Text("CleanupWarning") + string.Join("；", warnings.Distinct()) : "";
        StatusText.Text = string.Format(AppLocalization.Text("CleanupCount"), _rows.Count) + warningText +
            (_scanOrphans ? AppLocalization.Text("OrphanWarning") : "");
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not CleanupRow row) return;
        var parts = row.Item.Confidence.ConfidenceParts.Select(x => $"{x.Change:+#;-#;0}: {x.Reason}");
        MessageBox.Show(this, string.Join(Environment.NewLine, parts.DefaultIfEmpty(AppLocalization.Text("CleanupNoEvidence"))),
            AppLocalization.Text("CleanupDetailsTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !_inventoryComplete || !_scanComplete || ChangesAttempted) return;
        ResultsGrid.CommitEdit();
        ResultsGrid.CommitEdit();
        var selected = _rows.Where(x => x.Selected && !x.Processed).ToArray();
        if (selected.Length == 0)
        {
            MessageBox.Show(this, AppLocalization.Text("CleanupChoose"), AppLocalization.Text("CleanupNoSelection"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var detail = string.Join(Environment.NewLine, selected.Take(10).Select(x => "• " + x.Name));
        if (selected.Length > 10) detail += Environment.NewLine + string.Format(AppLocalization.Text("CleanupMore"), selected.Length - 10);
        var text = string.Format(AppLocalization.Text("CleanupConfirm"), selected.Length) + "\n\n" + detail;
        if (MessageBox.Show(this, text, AppLocalization.Text("CleanupConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var registryPaths = selected.Select(x => x.Item).OfType<RegistryKeyJunk>()
            .Select(x => x.FullRegKeyPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string backupDirectory = null;
        if (registryPaths.Length > 0)
        {
            MessageBox.Show(this, AppLocalization.Text("CleanupBackupHint"), AppLocalization.Text("CleanupBackupTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            var folder = new OpenFolderDialog { Title = AppLocalization.Text("CleanupBackupChoose") };
            if (folder.ShowDialog(this) != true) return;
            backupDirectory = Path.Combine(folder.FolderName, "BCU-registry-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        }
        else if (selected.Any(x => x.Item is StartupJunkNode or RunProcessJunk) &&
                 MessageBox.Show(this, AppLocalization.Text("CleanupNoBackup"), AppLocalization.Text("CleanupNoBackupTitle"), MessageBoxButton.YesNo,
                     MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        SetBusy(true, AppLocalization.Text("CleanupWorking"));
        try
        {
            if (registryPaths.Length > 0)
            {
                try { await Task.Run(() => ExportRegistry(registryPaths, backupDirectory)); }
                catch (Exception ex)
                {
                    StatusText.Text = AppLocalization.Text("CleanupBackupFailed") + ex.Message;
                    MessageBox.Show(this, StatusText.Text, AppLocalization.Text("CleanupBackupFailedTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
            await ProcessSelectedAsync(selected, item => Task.Run(item.Delete), backupDirectory);
        }
        finally { SetBusy(false); }
    }

    private async Task ProcessSelectedAsync(CleanupRow[] selected, Func<IJunkResult, Task> delete, string backupDirectory)
    {
        if (!_scanComplete || ChangesAttempted || selected.Length == 0) return;
        // Candidates came from a snapshot that is no longer reliable once
        // any deletion is attempted, even if the operation throws.
        _scanComplete = false;
        var succeeded = 0;
        var failed = 0;
        var unverified = 0;
        try
        {
            foreach (var row in selected)
            {
                try
                {
                    await _outcome.ProcessAsync(row.Item, delete);
                    if (row.Item is RunProcessJunk)
                    {
                        row.Status = AppLocalization.Text("CleanupUnverified");
                        unverified++;
                    }
                    else
                    {
                        row.Status = AppLocalization.Text("CleanupProcessed");
                        succeeded++;
                    }
                }
                catch (Exception ex) { row.Status = AppLocalization.Text("CleanupFailed") + ex.Message; failed++; }
                row.Processed = true;
                row.Selected = false;
            }
            ResultsGrid.Items.Refresh();
            StatusText.Text = string.Format(AppLocalization.Text("CleanupSummary"), succeeded, failed, unverified) +
                (backupDirectory == null ? "" : AppLocalization.Text("CleanupBackupLocation") + backupDirectory) +
                AppLocalization.Choose(" 请重新扫描后继续清理。", " Scan again to continue cleanup.");
        }
        finally
        {
            if (ChangesAttempted && _onInventoryChanged != null)
            {
                try { await _onInventoryChanged(); }
                catch (Exception ex)
                {
                    StatusText.Text += AppLocalization.Choose(" 应用列表刷新失败：", " Application list refresh failed: ") + ex.Message;
                }
            }
        }
    }

    private static void ExportRegistry(IReadOnlyList<string> paths, string directory)
    {
        Directory.CreateDirectory(directory);
        for (var i = 0; i < paths.Count; i++)
        {
            var file = Path.Combine(directory, $"registry-{i + 1:D4}.reg");
            RegistryEditService.Export(paths[i], file);
        }
    }

    private void SetBusy(bool busy, string status = null)
    {
        _busy = busy;
        if (status != null) StatusText.Text = status;
        ResultsGrid.IsEnabled = !busy;
        DetailsButton.IsEnabled = !busy;
        DeleteButton.IsEnabled = !busy && _inventoryComplete && _scanComplete && _rows.Any(x => !x.Processed);
        CloseButton.IsEnabled = !busy;
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_busy) e.Cancel = true;
    }

    private sealed class CleanupRow
    {
        public CleanupRow(IJunkResult item) { Item = item; }
        public IJunkResult Item { get; }
        public bool Selected { get; set; }
        public bool Processed { get; set; }
        public string Application => Item.Application?.DisplayName ?? "—";
        public string Kind => Item is RegistryValueJunk ? AppLocalization.Text("CleanupRegistryValue") : Item is RegistryKeyJunk ? AppLocalization.Text("CleanupRegistryKey") :
            Item is FileSystemJunk ? AppLocalization.Text("CleanupFile") : Item is StartupJunkNode ? AppLocalization.Text("CleanupStartup") : Item is RunProcessJunk ? AppLocalization.Text("CleanupCommand") : Item.GetType().Name;
        public string Confidence => Item.Confidence.GetConfidence().ToString();
        public string Name => Item.GetDisplayName();
        public string Status { get; set; } = AppLocalization.Text("CleanupPending");
    }
}

// Record attempted changes even when a deletion throws: the underlying operation may
// already have changed part of the system. Command results cannot be verified here.
internal sealed class CleanupOutcome
{
    private readonly HashSet<ApplicationUninstallerEntry> _targets;
    private readonly HashSet<ApplicationUninstallerEntry> _processed = new();

    internal CleanupOutcome(IEnumerable<ApplicationUninstallerEntry> targets) => _targets = new(targets);

    public bool ChangesAttempted { get; private set; }
    public IReadOnlyCollection<ApplicationUninstallerEntry> ProcessedApplications => _processed.ToArray();

    public Task ProcessAsync(IJunkResult item) => ProcessAsync(item, candidate => Task.Run(candidate.Delete));

    internal async Task ProcessAsync(IJunkResult item, Func<IJunkResult, Task> delete)
    {
        ChangesAttempted = true;
        await delete(item).ConfigureAwait(false);
        if (item is not RunProcessJunk && item.Application != null && _targets.Contains(item.Application))
            _processed.Add(item.Application);
    }
}
