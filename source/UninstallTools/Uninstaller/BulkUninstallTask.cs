/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Klocman.Extensions;
using Klocman.Tools;

namespace UninstallTools.Uninstaller
{
    public sealed class BulkUninstallTask : IDisposable
    {
        private readonly object _operationLock = new();
        private int _concurrentUninstallerCount = 1;
        private bool _oneLoudLimit = true;
        private volatile bool _finished;
        private bool _aborted;
        private bool _disposed;
        private bool _queuePaused;
        private Thread? _workerThread;

        internal BulkUninstallTask(IReadOnlyList<BulkUninstallEntry> taskList, BulkUninstallConfiguration configuration)
        {
            Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

            ArgumentNullException.ThrowIfNull(taskList);
            if (taskList.Count < 1) throw new ArgumentException("Task list can't be empty");

            AllUninstallersList = new List<BulkUninstallEntry>(taskList.Count);
            for (var index = 0; index < taskList.Count; index++)
            {
                var bulkUninstallEntry = taskList[index];
                bulkUninstallEntry.Id = index + 1;
                bulkUninstallEntry.Changed += WakeQueue;
                AllUninstallersList.Add(bulkUninstallEntry);
            }
        }

        public bool Aborted
        {
            get { lock (_operationLock) return _aborted; }
            set { lock (_operationLock) { _aborted = value; Monitor.PulseAll(_operationLock); } }
        }

        public BulkUninstallConfiguration Configuration { get; }

        public bool Finished => _finished;

        public IList<BulkUninstallEntry> AllUninstallersList { get; }

        public int ConcurrentUninstallerCount
        {
            get { lock (_operationLock) return _concurrentUninstallerCount; }
            set
            {
                lock (_operationLock)
                {
                    _concurrentUninstallerCount = Math.Clamp(value, 1, 1000);
                    Monitor.PulseAll(_operationLock);
                }
            }
        }

        public bool OneLoudLimit
        {
            get { lock (_operationLock) return _oneLoudLimit; }
            set { lock (_operationLock) { _oneLoudLimit = value; Monitor.PulseAll(_operationLock); } }
        }

        private void WakeQueue()
        {
            lock (_operationLock) Monitor.PulseAll(_operationLock);
        }

        public void Dispose()
        {
            lock (_operationLock)
            {
                if (_disposed) return;
                OnStatusChanged = null;
                foreach (var entry in AllUninstallersList) entry.Changed -= WakeQueue;
                _disposed = true;
                if (!_finished) _aborted = true;
                _finished = true;
                Monitor.PulseAll(_operationLock);
            }
        }

        public event EventHandler? OnStatusChanged;

        // Synchronize with dispatch, including the decision that no pending work remains.
        // Never hold the scheduler lock while showing a dialog or running user code.
        public bool WithQueuePaused(Action review)
        {
            ArgumentNullException.ThrowIfNull(review);
            lock (_operationLock)
            {
                if (_disposed || _aborted || _queuePaused ||
                    AllUninstallersList.Any(x => x.IsRunning))
                    return false;

                _queuePaused = true;
                foreach (var entry in AllUninstallersList) entry.QueuePaused = true;
            }

            try
            {
                review();
                return true;
            }
            finally
            {
                lock (_operationLock)
                {
                    foreach (var entry in AllUninstallersList)
                    {
                        if (_aborted || _disposed) entry.SkipWaiting();
                        entry.QueuePaused = false;
                    }
                    _queuePaused = false;
                    Monitor.PulseAll(_operationLock);
                }
            }
        }

        public void Start() => Start(wait: false);

        // Console callers own the queue loop on their current thread. The UI
        // runs the same loop in the background and observes status changes.
        public void RunToCompletion() => Start(wait: true);

        private void Start(bool wait)
        {
            bool restarting;
            lock (_operationLock)
            {
                if (_disposed || _queuePaused || (!_finished && _workerThread?.IsAlive == true))
                    return;

                _aborted = false;
                restarting = _finished;
                _finished = false;
                _workerThread = wait ? Thread.CurrentThread :
                    new Thread(UninstallWorkerThread) { Name = "RunBulkUninstall_Worker" };
                if (!wait) _workerThread.Start();
            }
            if (restarting) OnStatusChanged?.Invoke(this, EventArgs.Empty);
            if (wait) UninstallWorkerThread();
        }

        private void UninstallWorkerThread()
        {
            while (true)
            {
                bool done;
                lock (_operationLock)
                {
                    // Checking the queue and going to sleep share the same lock.
                    // A completion, resume or cancellation cannot be lost between them.
                    var state = AdvanceLocked();
                    // Notify observers after a wake even if the next dispatch is blocked.
                    // A completed entry must leave the UI immediately, including on abort.
                    if (state == QueueState.Blocked) Monitor.Wait(_operationLock);
                    done = state == QueueState.Drained;
                    if (done) _finished = true;
                }
                OnStatusChanged?.Invoke(this, EventArgs.Empty);
                if (done) return;
            }
        }

        internal bool AdvanceQueue()
        {
            QueueState state;
            lock (_operationLock) state = AdvanceLocked();
            if (state == QueueState.Dispatched) OnStatusChanged?.Invoke(this, EventArgs.Empty);
            return state != QueueState.Drained;
        }

        private enum QueueState { Blocked, Dispatched, Drained }

        private QueueState AdvanceLocked()
        {
            if (_queuePaused) return QueueState.Blocked;
            if (_aborted || _disposed)
            {
                foreach (var entry in AllUninstallersList)
                    if (!entry.IsRunning) entry.SkipWaiting();
                return _disposed || !AllUninstallersList.Any(entry => entry.IsRunning)
                    ? QueueState.Drained : QueueState.Blocked;
            }

            var running = AllUninstallersList.Where(entry => entry.IsRunning).ToList();
            if (running.Count >= _concurrentUninstallerCount) return QueueState.Blocked;
            var loudBlocked = _oneLoudLimit && running.Any(entry => !entry.IsSilentPossible);
            var pending = running.Count > 0;
            foreach (var entry in AllUninstallersList)
            {
                if (entry.CurrentStatus == UninstallStatus.Paused) pending = true;
                if (entry.CurrentStatus != UninstallStatus.Waiting) continue;
                pending = true;
                if (entry.IsRunning || (loudBlocked && !entry.IsSilentPossible) ||
                    running.Any(other => Collide(entry.UninstallerEntry, other.UninstallerEntry))) continue;

                entry.RunUninstaller(new BulkUninstallEntry.RunUninstallerOptions(
                    Configuration.RetryFailedQuiet, Configuration.PreferQuiet, Configuration.Simulate, this));
                return QueueState.Dispatched;
            }
            return pending ? QueueState.Blocked : QueueState.Drained;
        }

        // Use the same exclusion group in both directions. Windows Installer
        // itself arbitrates external clients and reports busy (1618) at launch.
        private static UninstallerType Group(UninstallerType type) => type switch
        {
            UninstallerType.InnoSetup or UninstallerType.Steam or UninstallerType.Nsis or
                UninstallerType.StoreApp or UninstallerType.SimpleDelete or UninstallerType.Oculus => type,
            _ => UninstallerType.Msiexec
        };

        internal static bool Collide(ApplicationUninstallerEntry left, ApplicationUninstallerEntry right)
        {
            if (Group(left.UninstallerKind) == Group(right.UninstallerKind)) return true;
            var publisher = left.PublisherTrimmed;
            if (!string.IsNullOrEmpty(publisher) &&
                publisher.Equals(right.PublisherTrimmed, StringComparison.OrdinalIgnoreCase)) return true;

            var first = left.InstallLocation;
            var second = right.InstallLocation;
            return !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second) &&
                (PathTools.IsFilesystemPathInsideBasePath(first, second, true) ||
                 PathTools.IsFilesystemPathInsideBasePath(second, first, true));
        }
    }
}
