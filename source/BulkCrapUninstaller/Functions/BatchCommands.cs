#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.Forms;

namespace BulkCrapUninstaller.Functions;

internal sealed class BatchCommands : IDisposable
{
    private readonly Settings _settings;
    private readonly Func<string, int> _execute;
    private volatile string? _pre;
    private volatile string? _post;

    internal BatchCommands(UninstallOptions options, Settings settings, Func<string, int> execute)
    {
        _settings = settings;
        _execute = execute;
        if (!options.RunCommands) return;
        _pre = options.PreCommands;
        _post = options.PostCommands;
        settings.PropertyChanged += SettingsChanged;
        RevokeChangedCommands();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs args) => RevokeChangedCommands();

    // Live settings may revoke an approved action, never supply a new one.
    // Workers only read the immutable text retained from confirmation.
    private void RevokeChangedCommands()
    {
        if (!_settings.ExternalEnable || _settings.AdvancedSimulate)
        {
            _pre = _post = null;
            return;
        }
        if (_pre != _settings.ExternalPreCommands) _pre = null;
        if (_post != _settings.ExternalPostCommands) _post = null;
    }

    public void Dispose()
    {
        _settings.PropertyChanged -= SettingsChanged;
        _pre = _post = null;
    }

    internal bool HasPreCommands => !string.IsNullOrWhiteSpace(_pre);
    internal bool HasPostCommands => !string.IsNullOrWhiteSpace(_post);
    internal void RunPreCommands(LoadingProgress controller) => Run(true, controller);
    internal void RunPostCommands(LoadingProgress controller) => Run(false, controller);

    private void Run(bool before, LoadingProgress controller)
    {
        var commands = before ? _pre : _post;
        if (string.IsNullOrWhiteSpace(commands)) return;
        var lines = commands.SplitNewlines(StringSplitOptions.RemoveEmptyEntries);
        var failure = System.Text.CompositeFormat.Parse(Localisable.MessageBoxes_ExternalCommandFailed_Message);
        for (var i = 0; i < lines.Length; i++)
        {
            controller.CancellationToken.ThrowIfCancellationRequested();
            controller.Report(i, lines.Length);
            var line = lines[i];
            try
            {
                if ((before ? _pre : _post) == null) return;
                var exit = _execute(line);
                if (exit != 0) throw new IOException($"Exit code {exit}.");
            }
            catch (Exception ex) when (AppUninstaller.IsOperationFailure(ex))
            {
                throw new IOException(string.Format(CultureInfo.CurrentCulture, failure, line)
                    + Localisable.MessageBoxes_Error_details + ex.Message, ex);
            }
        }
        controller.CancellationToken.ThrowIfCancellationRequested();
    }
}
