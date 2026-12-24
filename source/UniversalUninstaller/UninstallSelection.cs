using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Klocman;
using Klocman.Forms;
using Klocman.Tools;
using UniversalUninstaller.Properties;

namespace UniversalUninstaller;

internal sealed partial class UninstallSelection : Form
{
    private static readonly CompositeFormat TitleFormat = CompositeFormat.Parse(Localisation.UninstallSelection_Title);
    private readonly string _target;
    private RemovalPlan? _plan;

    // Closing the window or cancelling work never confirms an uninstall.
    internal int ExitCode { get; private set; } = 1;

    internal UninstallSelection(DirectoryInfo target)
    {
        InitializeComponent();
        _target = target.FullName;
        buttonDelete.Enabled = false;
        Text = string.Format(CultureInfo.CurrentCulture, TitleFormat, target.Name);
        try { Icon = ProcessTools.GetIconFromEntryExe(); }
        catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException)
        {
            LogWriter.WriteExceptionToLog(ex);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var error = LoadingDialog.ShowDialog(this, Text,
            progress => _plan = FolderRemoval.Review(_target, progress.CancellationToken), waitForWorkOnCancel: true);
        if (error != null || _plan == null)
        {
            Finish(error);
            return;
        }
        targetList1.Populate(_plan.Root);
        buttonDelete.Enabled = true;
    }

    private void buttonDelete_Click(object? sender, EventArgs e)
    {
        var plan = _plan;
        if (plan == null || !plan.HasSelection) return;
        buttonDelete.Enabled = false;
        var result = 1;
        var error = LoadingDialog.ShowDialog(this, Localisation.UninstallSelection_DeleteProgress_Title,
            progress => result = plan.DeleteSelected(progress.CancellationToken), waitForWorkOnCancel: true);
        if (error == null) ExitCode = result;
        Finish(error);
    }

    private void Finish(Exception? error)
    {
        if (error != null && error is not OperationCanceledException)
        {
            ExitCode = 161;
            LogWriter.WriteExceptionToLog(error);
            MessageBox.Show(this, error.Message, Localisation.UninstallSelection_DeleteProgress_FailedTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        Close();
    }

    private void buttonCancel_Click(object? sender, EventArgs e) => Close();
}
