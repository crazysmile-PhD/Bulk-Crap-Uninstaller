/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using Klocman.Extensions;
using Klocman.Localising;

namespace UninstallTools.Uninstaller
{
    public sealed class BulkUninstallTask : IDisposable
    {
        private readonly object _operationLock = new();
        private int _concurrentUninstallerCount = 1;
        private volatile bool _finished;
        private bool _aborted;
        private bool _disposed;
        private bool _queuePaused;
        private Thread _workerThread;
        private volatile bool _quietAutomationEnabled;






        internal BulkUninstallTask(IReadOnlyList<BulkUninstallEntry> taskList, BulkUninstallConfiguration configuration)
        {
            Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _quietAutomationEnabled = configuration.Daemon.Enabled;

            if (taskList == null) throw new ArgumentNullException(nameof(taskList));
            if (taskList.Count < 1) throw new ArgumentException("Task list can't be empty");

            AllUninstallersList = new List<BulkUninstallEntry>();
            for (var index = 0; index < taskList.Count; index++)
            {
                var bulkUninstallEntry = taskList[index];
                bulkUninstallEntry.Id = index + 1;
                AllUninstallersList.Add(bulkUninstallEntry);
            }
        }

        public bool Aborted
        {
            get { lock (_operationLock) return _aborted; }
            set { lock (_operationLock) _aborted = value; }
        }

        public BulkUninstallConfiguration Configuration { get; }
        internal bool QuietAutomationEnabled => _quietAutomationEnabled;

        public bool Finished => _finished;

        public IList<BulkUninstallEntry> AllUninstallersList { get; }

        public int ConcurrentUninstallerCount
        {
            get { return _concurrentUninstallerCount; }
            set { _concurrentUninstallerCount = Math.Min(1000, Math.Max(1, value)); }
        }

        public bool OneLoudLimit { get; set; } = true;

        public void Dispose()
        {
            lock (_operationLock)
            {
                OnStatusChanged = null;
                _disposed = true;
                if (!_finished) _aborted = true;
                _finished = true;
            }
        }

        public event EventHandler OnStatusChanged;

        public static object DisplayNameAspectGetter(object rowObj)
        {
            var temp = rowObj as BulkUninstallEntry;
            return temp?.UninstallerEntry.DisplayName;
        }

        public static object IsSilentAspectGetter(object rowObj)
        {
            var temp = rowObj as BulkUninstallEntry;
            return temp?.IsSilentPossible.ToYesNo();
        }

        public static object StatusAspectGetter(object rowObj)
        {
            if (rowObj is not BulkUninstallEntry temp) return null;

            var name = temp.CurrentStatus.GetLocalisedName();
            if (temp.CurrentError != null)
                name = string.Concat(name, " - ", temp.CurrentError.Message);
            return name;
        }

        // Synchronize with dispatch, including the decision that no pending work remains.
        // Never hold the scheduler lock while showing a dialog or running user code.
        public bool WithQueuePaused(Action review)
        {
            ArgumentNullException.ThrowIfNull(review);
            lock (_operationLock)
            {
                if (_disposed || _aborted || _queuePaused ||
                    AllUninstallersList.Any(x => x.IsRunning || x.CurrentStatus == UninstallStatus.Uninstalling))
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
                        if (_aborted || _disposed) entry.SkipWaiting(false);
                        entry.QueuePaused = false;
                    }
                    _queuePaused = false;
                    Monitor.PulseAll(_operationLock);
                }
            }
        }

        public void Start()
        {
            bool restarting;
            lock (_operationLock)
            {
                if (_disposed || _queuePaused || (!_finished && _workerThread?.IsAlive == true))
                    return;

                _aborted = false;
                restarting = _finished;
                _finished = false;
                _workerThread = new Thread(UninstallWorkerThread) { Name = "RunBulkUninstall_Worker" };
                _workerThread.Start();
            }
            if (restarting) OnStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        private void UninstallWorkerThread()
        {
            var targetList = AllUninstallersList;
            var configuration = Configuration;
            if (targetList == null || configuration == null)
                throw new ArgumentException("BulkUninstallTask is incomplete, this should not have happened.");

            if (_quietAutomationEnabled && configuration.PreferQuiet
                && AllUninstallersList.Any(x => x.IsSilentPossible))
                StartAutomationDaemon();

            try
            {
                do
                {
                    Thread.Sleep(500);
                } while (AdvanceQueue());
            }
            finally
            {
                StopAutomationDaemon();
                lock (_operationLock)
                {
                    // A review may have started while the daemon was shutting down.
                    while (_queuePaused) Monitor.Wait(_operationLock);
                    _finished = true;
                }
                OnStatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        // Return false only when the worker can finish. Never dispatch a partial resume.
        internal bool AdvanceQueue()
        {
            lock (_operationLock)
            {
                if (_queuePaused) return true;
                if (_aborted || _disposed)
                    AllUninstallersList.ForEach(x => x.SkipWaiting(false));

                // Read IsRunning first: a worker can put itself back in Waiting for a retry.
                if (!AllUninstallersList.Any(x => x.IsRunning ||
                    x.CurrentStatus is UninstallStatus.Waiting or UninstallStatus.Paused))
                    return false;

                if (_aborted || _disposed || AllUninstallersList.Count(x => x.IsRunning) >= ConcurrentUninstallerCount)
                    return true;

                var result = GetNextUninstaller();
                if (result == null) return true;
                result.RunUninstaller(
                    new BulkUninstallEntry.RunUninstallerOptions(Configuration.AutoKillStuckQuiet,
                        Configuration.RetryFailedQuiet, Configuration.PreferQuiet, Configuration.Simulate, this));
            }

            OnStatusChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        private BulkUninstallEntry GetNextUninstaller()
        {
            var running =
                AllUninstallersList.Where(x => x.CurrentStatus == UninstallStatus.Uninstalling).ToList();
            var runningTypes = running.Select(y => y.UninstallerEntry.UninstallerKind).ToList();
            var loudBlocked = OneLoudLimit && running.Any(y => !y.IsSilentPossible);

            return AllUninstallersList.FirstOrDefault(x =>
            {
                if (x.CurrentStatus != UninstallStatus.Waiting || (loudBlocked && !x.IsSilentPossible))
                    return false;

                if (CheckForTypeCollisions(x.UninstallerEntry.UninstallerKind, runningTypes))
                    return false;

                if (CheckForAdvancedCollisions(x.UninstallerEntry, running.Select(y => y.UninstallerEntry)))
                    return false;

                return true;
            });
        }

        private void StopAutomationDaemon()
        {
            try
            {
                using (_client)
                using (_writer)
                {
                    _writer?.WriteLine(@"stop");
                    _client = null;
                    _writer = null;
                }

                if (_quietUninstallDaemonProcess != null && !_quietUninstallDaemonProcess.HasExited)
                    _quietUninstallDaemonProcess.WaitForExit(7000);
            }
            catch (SystemException ex)
            {
                Trace.WriteLine(@"Failed to peacefully close automatizer daemon: " + ex);

                try { _quietUninstallDaemonProcess?.Kill(); }
                catch (SystemException) { }
            }

            _quietUninstallDaemonProcess = null;
        }

        Process _quietUninstallDaemonProcess;

        private void StartAutomationDaemon()
        {
            if (!Configuration.Daemon.HelperExists)
                _quietAutomationEnabled = false;
            else
            {
                try
                {
                    _quietUninstallDaemonProcess = Process.Start(Configuration.Daemon.HelperPath, "/d");

                    try
                    {
                        _client = new NamedPipeClientStream(".", "UninstallAutomatizerDaemon", PipeDirection.Out);
                        _writer = new StreamWriter(_client);

                        _client.Connect(7000);
                        _writer.AutoFlush = true;
                    }
                    catch (SystemException ex)
                    {
                        _quietAutomationEnabled = false;

                        Trace.WriteLine(@"Failed to connect to automatization daemon: " + ex);

                        StopAutomationDaemon();
                    }
                }
                catch (SystemException ex)
                {
                    _quietAutomationEnabled = false;

                    Trace.WriteLine(@"Failed to start automatization daemon:" + ex);
                }
            }
        }

        private NamedPipeClientStream _client;
        private StreamWriter _writer;

        internal void SendProcessesToWatchToDeamon(IEnumerable<int> processIdsToAutomate)
        {
            if (_writer == null || _client == null || !_client.IsConnected) return;

            var pidList = processIdsToAutomate.ToList();

            foreach (var pid in pidList)
            {
                Debug.WriteLine("Sending pid: " + pid + " to automatizer daemon");
                _writer.WriteLine(pid.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static bool CheckForAdvancedCollisions(ApplicationUninstallerEntry target,
            IEnumerable<ApplicationUninstallerEntry> running)
        {
            var entries = running.ToList();

            if (entries.Any(x => x.PublisherTrimmed.Equals(
                target.PublisherTrimmed, StringComparison.InvariantCultureIgnoreCase)))
                return true;

            if (target.InstallLocation.IsNotEmpty() &&
                entries.Any(x => x.InstallLocation.IsNotEmpty() &&
                                 (x.InstallLocation.StartsWith(target.InstallLocation, StringComparison.InvariantCultureIgnoreCase) ||
                                  target.InstallLocation.StartsWith(x.InstallLocation, StringComparison.InvariantCultureIgnoreCase))))
                return true;

            if (target.UninstallerKind == UninstallerType.Msiexec)
            {
                var processes = Process.GetProcessesByName("msiexec");
                if (processes.Length > 1)
                    return true;
            }

            return false;
        }

        private static bool CheckForTypeCollisions(UninstallerType target, IEnumerable<UninstallerType> running)
        {
            switch (target)
            {

                case UninstallerType.Msiexec:
                case UninstallerType.InstallShield:
                case UninstallerType.SdbInst:
                case UninstallerType.WindowsFeature:
                case UninstallerType.WindowsUpdate:
                case UninstallerType.Unknown:

                case UninstallerType.Chocolatey:

                case UninstallerType.PowerShell:
                    target = UninstallerType.Msiexec;
                    break;


                case UninstallerType.InnoSetup:
                case UninstallerType.Steam:
                case UninstallerType.Nsis:
                case UninstallerType.StoreApp:
                case UninstallerType.SimpleDelete:
                    break;

                default:
                    Debug.Fail("Unhandled UninstallerType - " + target);
                    goto case UninstallerType.Unknown;
            }

            foreach (var item in running)
            {
                var x = item;
                if (x == UninstallerType.InstallShield || x == UninstallerType.WindowsFeature || x == UninstallerType.SdbInst || x == UninstallerType.Unknown)
                    x = UninstallerType.Msiexec;

                if (x == target)
                {
                    return true;
                }
            }

            return false;
        }
    }
}