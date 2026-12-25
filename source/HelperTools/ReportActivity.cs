using System;
using System.Collections.Generic;

namespace Klocman;

// Only these actions can enter an issue. Never use window titles, input values,
// application names, command lines or exception messages as activity labels.
internal enum ReportActivity
{
    Launch,
    Scan,
    ScanComplete,
    ScanIncomplete,
    Uninstall,
    QuietUninstall,
    ReviewLeftovers,
    RemoveLeftovers,
    ReviewRegistrations,
    StartupManager
}

internal sealed class ActivityHistory
{
    internal static ActivityHistory Current { get; } = new();
    private const int Capacity = 8;
    private readonly Queue<ReportActivity> _recent = new(Capacity);

    internal void Record(ReportActivity action)
    {
        lock (_recent)
        {
            if (_recent.Count == Capacity) _recent.Dequeue();
            _recent.Enqueue(action);
        }
    }

    internal string[] Describe()
    {
        lock (_recent) return Array.ConvertAll(_recent.ToArray(), Name);
    }

    private static string Name(ReportActivity action) => action switch
    {
        ReportActivity.Launch => "Launch",
        ReportActivity.Scan => "Scan applications",
        ReportActivity.ScanComplete => "Scan complete",
        ReportActivity.ScanIncomplete => "Scan incomplete",
        ReportActivity.Uninstall => "Uninstall",
        ReportActivity.QuietUninstall => "Quiet uninstall",
        ReportActivity.ReviewLeftovers => "Review leftovers",
        ReportActivity.RemoveLeftovers => "Remove leftovers",
        ReportActivity.ReviewRegistrations => "Review uninstall registrations",
        ReportActivity.StartupManager => "Manage startup",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}
