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
        private long _run;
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

        internal long CurrentRun
        {
            get { lock (_operationLock) return _run; }
        }

        internal bool TryAbort(long run)
        {
            lock (_operationLock)
            {
                if (_disposed || _finished || _aborted || _run != run) return false;
                _aborted = true;
                Monitor.PulseAll(_operationLock);
                return true;
            }
        }

        // A retry approval belongs to the run that prompted it. The process check can
        // pump messages, so recheck the run and the actual mode at queue admission.
        internal bool TryQueueInteractive(long run, BulkUninstallEntry[] entries, bool requireAlternative)
        {
            lock (_operationLock)
            {
                if (_disposed || _aborted || _queuePaused || _run != run) return false;
                var queued = false;
                foreach (var entry in entries)
                    queued |= entry.TryQueueInteractive(requireAlternative);
                return queued;
            }
        }

        public BulkUninstallConfiguration Configuration { get; }

        public bool Finished => _finished;
        internal bool QueuePaused { get { lock (_operationLock) return _queuePaused; } }

        internal long? FinishedRun
        {
            get { lock (_operationLock) return _finished && !_disposed ? _run : null; }
        }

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
                _run++;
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
                    var state = AdvanceLocked();
                    if (state == QueueState.Blocked) Monitor.Wait(_operationLock);
                    done = state == QueueState.Drained;
                    if (done) _finished = true;
                }
                OnStatusChanged?.Invoke(this, EventArgs.Empty);
                if (done) return;
            }
        }

        internal bool AdvanceQueue() => AdvanceQueue(null);

        internal bool AdvanceQueue(Action<BulkUninstallEntry>? beforeDispatch)
        {
            QueueState state;
            lock (_operationLock) state = AdvanceLocked(beforeDispatch);
            if (state == QueueState.Dispatched) OnStatusChanged?.Invoke(this, EventArgs.Empty);
            return state != QueueState.Drained;
        }

        private enum QueueState { Blocked, Dispatched, Drained }

        private QueueState AdvanceLocked(Action<BulkUninstallEntry>? beforeDispatch = null)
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
            var options = new BulkUninstallEntry.RunUninstallerOptions(
                Configuration.RetryFailedQuiet, Configuration.PreferQuiet, Configuration.Simulate, this);
            var loudBlocked = _oneLoudLimit && running.Any(entry => !entry.UseQuietCommand(options));
            var pending = running.Count > 0;
            foreach (var entry in AllUninstallersList)
            {
                if (entry.CurrentStatus == UninstallStatus.Paused) pending = true;
                if (entry.CurrentStatus != UninstallStatus.Waiting) continue;
                pending = true;
                if (running.Any(other => Collide(entry.UninstallerEntry, other.UninstallerEntry))) continue;

                beforeDispatch?.Invoke(entry);
                if (entry.TryRunUninstaller(options, loudBlocked)) return QueueState.Dispatched;
            }
            return pending ? QueueState.Blocked : QueueState.Drained;
        }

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
