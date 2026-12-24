/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UninstallTools.Factory
{
    internal sealed class ConcurrentApplicationFactory : IDisposable
    {
        private readonly Lock _progressLock = new();
        private readonly CancellationTokenSource _stop;
        private readonly Task<List<ApplicationUninstallerEntry>> _scan;
        private ListGenerationProgress? _latest;
        private ListGenerationProgress.ListGenerationCallback? _forward;

        public ConcurrentApplicationFactory(
            Func<ListGenerationProgress.ListGenerationCallback, CancellationToken, List<ApplicationUninstallerEntry>> scan,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(scan);
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = _stop.Token;
            _scan = Task.Run(() => scan(ReportProgress, token), token);
        }

        private void ReportProgress(ListGenerationProgress report)
        {
            lock (_progressLock)
            {
                _stop.Token.ThrowIfCancellationRequested();
                if (_forward == null)
                    _latest = Snapshot(report);
                else
                    _forward(report);
            }
        }

        // Sources can reuse their progress objects as soon as their callback returns.
        private static ListGenerationProgress Snapshot(ListGenerationProgress report)
        {
            var copy = new ListGenerationProgress(report.CurrentCount, report.TotalCount, report.Message);
            if (report.Inner != null)
                copy.Inner = Snapshot(report.Inner);
            return copy;
        }

        public List<ApplicationUninstallerEntry> GetResults(ListGenerationProgress.ListGenerationCallback callback,
            ListGenerationProgress parentProgress)
        {
            ArgumentNullException.ThrowIfNull(callback);
            ArgumentNullException.ThrowIfNull(parentProgress);

            void Forward(ListGenerationProgress report)
            {
                parentProgress.Inner = report;
                callback(parentProgress);
            }

            lock (_progressLock)
            {
                if (_latest != null)
                {
                    Forward(_latest);
                    _latest = null;
                }
                _forward = Forward;
            }
            return _scan.GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            if (!_scan.IsCompleted)
                WaitForCleanup(_stop.CancelAsync());
            WaitForCleanup(_scan);
            _stop.Dispose();
        }

        // GetResults propagates worker failures. Cleanup must also drain the scan
        // when the owner is already unwinding a different exception.
        private static void WaitForCleanup(Task task) =>
            task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
    }
}
