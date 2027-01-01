#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Controls;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.IO;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Forms;

internal sealed class BeginUninstallTaskWizard : Form
{
    private static readonly ComponentResourceManager Captions = new(typeof(BeginUninstallTaskWizard));
    private static readonly ComponentResourceManager OptionLabels = new(typeof(UninstallationSettings));
    private readonly bool _restoreAvailable = SysRestore.SysRestoreAvailable();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Font _bodyFont = new(SystemFonts.MessageBoxFont!.FontFamily, 10.5f);
    private readonly Font _titleFont = new(SystemFonts.MessageBoxFont!.FontFamily, 15f, FontStyle.Bold);
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, TabIndex = 0 };
    private readonly TabPage _review = Page("tabPage2");
    private readonly TabPage _related = Page("tabPage1");
    private readonly TabPage _options = Page("tabPage4");
    private readonly Label _summary = new() { AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left };
    private readonly Label _details = new() { Name = "summaryDetails", AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left };
    private readonly CheckBox _restore = new() { AutoSize = true, Anchor = AnchorStyles.Left, Text = Caption("label13") };
    private readonly Button _accept = ActionButton("button2");
    private readonly Button _cancel = ActionButton("buttonExit");
    private readonly CheckBox _profile = new()
    {
        Name = "checkBoxCleanProfileData", Text = Option("checkBoxCleanProfileData"),
        Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 7, 0, 3), UseVisualStyleBackColor = true
    };
    private readonly UninstallConfirmation _confirmation = new() { Dock = DockStyle.Fill };
    private RelatedUninstallerAdder? _suggestions;
    private bool _loadingRelated;
    private Button? _retryRelated;
    private IReadOnlyList<ApplicationUninstallerEntry> _selected = [];
    private IReadOnlyList<ApplicationUninstallerEntry> _all = [];
    private bool _quiet;
    private bool _checking;
    private YesNoAsk _restoreSetting;

    private static string Caption(string key) =>
        Captions.GetString(key + ".Text", CultureInfo.CurrentUICulture) ?? key;
    private static string Option(string key) =>
        OptionLabels.GetString(key + ".Text", CultureInfo.CurrentUICulture) ?? key;
    private static TabPage Page(string key) => new(Caption(key)) { Padding = new Padding(10), UseVisualStyleBackColor = true };
    private static Button ActionButton(string key) => new()
    {
        Name = key, Text = Caption(key), AutoSize = true, UseVisualStyleBackColor = true, Padding = new Padding(12, 4, 12, 4),
        MinimumSize = new Size(112, 44), Anchor = AnchorStyles.Right
    };

    private readonly Settings _settings;
    private readonly Func<CancellationToken, Task<List<RelatedUninstallerAdder.Candidate>>> _findRelated;
    private readonly Action<Exception> _reportRelatedError;

    internal BeginUninstallTaskWizard() : this(null, PremadeDialogs.GenericError) { }

    internal BeginUninstallTaskWizard(Func<CancellationToken, Task<List<RelatedUninstallerAdder.Candidate>>>? findRelated,
        Action<Exception> reportRelatedError, Settings? settings = null)
    {
        _settings = settings ?? Settings.Default;
        _findRelated = findRelated ?? (token => Task.Run(() => RelatedUninstallerAdder.Find(_selected, _all, token), token));
        _reportRelatedError = reportRelatedError;
        SuspendLayout();
        Text = Caption("$this");
        Font = _bodyFont;
        Icon = Resources.Icon_Logo;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MinimumSize = new Size(670, 420);
        ClientSize = new Size(916, 548);
        BackColor = SystemColors.Window;
        Padding = new Padding(16, 12, 16, 12);

        _tabs.Padding = new Point(20, 12);
        _tabs.TabPages.AddRange([_review, _related, _options]);
        _review.Controls.Add(_confirmation);
        _review.Controls.Add(_profile);
        _tabs.SelectedIndexChanged += ChangeTab;
        _confirmation.ChoicesChanged += (_, _) => UpdateSummary();
        _settings.PropertyChanged += OptionsChanged;

        _cancel.DialogResult = DialogResult.Cancel;
        _cancel.TabIndex = 2;
        CancelButton = _cancel;
        _accept.Click += Confirm;
        _accept.TabIndex = 1;
        DialogLayout.Primary(_accept);
        _restore.Padding = new Padding(0, 10, 4, 10);
        var footer = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Bottom, ColumnCount = 3, RowCount = 1,
            Padding = new Padding(0, 8, 0, 0), TabIndex = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(_restore, 0, 0);
        footer.Controls.Add(_accept, 1, 0);
        footer.Controls.Add(_cancel, 2, 0);

        var header = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(0, 0, 0, 10), TabStop = false
        };
        _summary.Font = _titleFont;
        header.Controls.Add(_summary);
        header.Controls.Add(_details);
        Controls.Add(_tabs);
        Controls.Add(footer);
        Controls.Add(header);
        ResumeLayout(true);
        ActiveControl = _cancel;
    }

    internal IReadOnlyList<BulkUninstallEntry> Results { get; private set; } = [];
    internal UninstallOptions Options { get; private set; }

    internal void Initialize(IReadOnlyList<ApplicationUninstallerEntry> selected,
        IReadOnlyList<ApplicationUninstallerEntry> inventory, bool quiet)
    {
        _quiet = quiet;
        _selected = selected;
        _all = inventory;
        _profile.Checked = _settings.CleanProfileData;
        _restoreSetting = _settings.MessagesRestorePoints;
        _restore.Checked = _restoreAvailable && _restoreSetting != YesNoAsk.No;
        RefreshChoices(true);
    }

    protected override void OnShown(EventArgs e)
    {
        UpdateSummary();
        base.OnShown(e);
        var area = Screen.FromControl(this).WorkingArea;
        if (Bounds.Width > area.Width || Bounds.Height > area.Height)
        {
            MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
            Bounds = Rectangle.Intersect(Bounds, area);
        }
        _cancel.Focus();
    }

    private void RefreshChoices(bool initialize)
    {
        var settings = _settings;
        if (_restoreSetting != settings.MessagesRestorePoints)
        {
            _restoreSetting = settings.MessagesRestorePoints;
            _restore.Checked = _restoreAvailable && _restoreSetting != YesNoAsk.No;
        }
        _confirmation.SetEntries(_selected.Concat(_suggestions?.Selected ?? []), _quiet,
            settings.AdvancedDisableProtection, initialize, settings.AdvancedIntelligentUninstallerSorting,
            settings.GenerateQuietCommands);
    }

    private async void ChangeTab(object? sender, EventArgs args)
    {
        if (_tabs.SelectedTab == _review)
        {
            RefreshChoices(false);
            _cancel.Focus();
            return;
        }

        UpdateSummary();
        if (_tabs.SelectedTab == _options && _options.Controls.Count == 0)
        {
            _options.AutoScroll = true;
            _options.Controls.Add(new UninstallationSettings(true, _settings) { Dock = DockStyle.Top, AutoSize = true });
        }
        if (_tabs.SelectedTab == _related) await LoadRelated().ConfigureAwait(true);
    }

    private async Task LoadRelated()
    {
        if (_suggestions != null || _loadingRelated || _lifetime.IsCancellationRequested) return;
        var token = _lifetime.Token;
        _loadingRelated = true;
        _retryRelated?.Dispose();
        _retryRelated = null;
        _related.UseWaitCursor = true;
        RelatedUninstallerAdder? page = null;
        try
        {
            var candidates = await _findRelated(token).ConfigureAwait(true);
            if (token.IsCancellationRequested) return;
            page = new RelatedUninstallerAdder { Dock = DockStyle.Fill };
            page.LoadCandidates(candidates);
            _related.Controls.Add(page);
            _suggestions = page;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (ExternalFailure.Deployment(error))
        {
            page?.Dispose();
            if (token.IsCancellationRequested) return;
            _retryRelated = new Button { AutoSize = true, Text = Localisable.RetryRelated, Dock = DockStyle.Top };
            _retryRelated.Click += async (_, _) => await LoadRelated().ConfigureAwait(true);
            _related.Controls.Add(_retryRelated);
            _reportRelatedError(error);
        }
        finally
        {
            _loadingRelated = false;
            if (!token.IsCancellationRequested) _related.UseWaitCursor = false;
        }
    }

    private void OptionsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Settings.GenerateQuietCommands)) RefreshChoices(false);
        if (args.PropertyName is nameof(Settings.UninstallConcurrency) or nameof(Settings.UninstallConcurrentMaxCount)
            or nameof(Settings.AdvancedSimulate) or nameof(Settings.DeepCleanup))
            UpdateSummary();
    }

    private void UpdateSummary()
    {
        var review = _tabs.SelectedIndex <= 0;
        var settings = _settings;
        var selected = _confirmation.Selected.ToList();
        var quiet = selected.Count(row => row.IsSilentPossible);
        var size = FileSize.SumFileSizes(selected.Select(row => row.UninstallerEntry.EstimatedSize));
        var simulate = settings.AdvancedSimulate;
        _summary.Text = $"{Caption("label7")}  {selected.Count}     ·     {Caption("label9")}  {size}";
        _details.Text = $"{UninstallConfirmation.Caption("olvColumnQuiet")}  {quiet} / {selected.Count}     ·     " +
            $"{Caption("label17")}  {(settings.UninstallConcurrency ? settings.UninstallConcurrentMaxCount : 1)}";
        _profile.Enabled = settings.DeepCleanup && !simulate && !_checking;
        _restore.Enabled = review && !simulate && _restoreAvailable && !_checking;
        _restore.Visible = review && !simulate;
        _accept.Text = !review ? Caption("tabPage2") : simulate ? Option("checkBoxSimulate") : Caption("button2");
        _accept.Enabled = !_checking && (!review || selected.Count > 0);
    }

    private async void Confirm(object? sender, EventArgs args)
    {
        if (_checking) return;
        if (_tabs.SelectedTab != _review)
        {
            _tabs.SelectedTab = _review;
            return;
        }
        var selected = _confirmation.Selected.ToArray();
        if (selected.Length == 0) return;

        var settings = _settings;
        var generateQuietCommands = settings.GenerateQuietCommands;
        var options = UninstallOptions.Capture(settings, _restore.Enabled && _restore.Checked,
            _profile.Enabled && _profile.Checked);
        var token = _lifetime.Token;
        _checking = true;
        _tabs.Enabled = false;
        _accept.Enabled = false;
        _restore.Enabled = false;
        try
        {
            if (!options.Simulate)
            {
                var apps = selected.Select(row => row.UninstallerEntry).ToArray();
                var skipSteam = !selected.Any(row => row.IsSilentPossible);
                UseWaitCursor = true;
                var running = await Task.Run(() => RunningApplications.Find(apps, _all, skipSteam, token), token).ConfigureAwait(true);
                if (token.IsCancellationRequested || !Visible) return;
                UseWaitCursor = false;
                if (!RunningApplications.Confirm(this, running)) return;
            }
            if (token.IsCancellationRequested || !Visible || generateQuietCommands != settings.GenerateQuietCommands) return;
            Results = selected;
            Options = options;
            DialogResult = DialogResult.OK;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (ExternalFailure.Deployment(error))
        {
            if (!token.IsCancellationRequested) PremadeDialogs.GenericError(error);
        }
        finally
        {
            _checking = false;
            if (!token.IsCancellationRequested && DialogResult != DialogResult.OK)
            {
                UseWaitCursor = false;
                _tabs.Enabled = true;
                _cancel.Focus();
                UpdateSummary();
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _settings.PropertyChanged -= OptionsChanged;
        _lifetime.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _settings.PropertyChanged -= OptionsChanged;
            _tabs.SelectedIndexChanged -= ChangeTab;
            _lifetime.Cancel();
            _lifetime.Dispose();
            _retryRelated?.Dispose();
            _suggestions?.Dispose();
            _profile.Dispose();
            _confirmation.Dispose();
            _restore.Dispose();
            _accept.Dispose();
            _cancel.Dispose();
            _details.Dispose();
            _summary.Dispose();
            _review.Dispose();
            _related.Dispose();
            _options.Dispose();
            _tabs.Dispose();
            _titleFont.Dispose();
            _bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal readonly record struct UninstallOptions(bool Simulate, bool RestoreRequested, bool ExternalEnabled,
    bool CleanProfileData = false, string? PreCommands = null, string? PostCommands = null)
{
    internal static UninstallOptions Capture(Settings settings, bool restoreRequested, bool cleanProfileData) =>
        new(settings.AdvancedSimulate, restoreRequested, settings.ExternalEnable, cleanProfileData,
            settings.ExternalPreCommands, settings.ExternalPostCommands);

    internal bool RunCommands => !Simulate && ExternalEnabled;
    internal bool CanBegin(Func<bool> createRestorePoint) => Simulate || !RestoreRequested || createRestorePoint();
}
