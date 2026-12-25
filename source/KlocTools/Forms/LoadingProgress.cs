#nullable enable
using System.Threading;

namespace Klocman.Forms;

// One atomic snapshot per report. The UI samples only the most recent one,
// even if a scanner reports thousands of files between paints.
internal sealed class LoadingProgress(CancellationToken cancellationToken)
{
    private readonly Lock _gate = new();
    private ProgressUpdate? _pending;

    internal CancellationToken CancellationToken { get; } = cancellationToken;

    internal void Report(int value, int maximum, string? message = null,
        int detailValue = 0, int detailMaximum = 0, string? detail = null)
    {
        CancellationToken.ThrowIfCancellationRequested();
        lock (_gate) _pending = new(value, maximum, message, detailValue, detailMaximum, detail);
    }

    internal ProgressUpdate? TakeLatest()
    {
        lock (_gate)
        {
            var update = _pending;
            _pending = null;
            return update;
        }
    }
}

internal readonly record struct ProgressUpdate(int Value, int Maximum, string? Message,
    int DetailValue, int DetailMaximum, string? Detail);
