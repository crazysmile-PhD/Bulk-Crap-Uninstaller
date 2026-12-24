/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.Extensions;
using Klocman.WindowsInstaller;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Properties;

namespace UninstallTools.Uninstaller
{
    public class BulkUninstallEntry
    {
        private static readonly HashSet<string> NamesOfIgnoredProcesses =
            WindowsTools.GetInstalledWebBrowsers().Select(s =>
            {
                try
                {
                    return Path.GetFileNameWithoutExtension(s);
                }
                catch (ArgumentException)
                {
                    try
                    {
                        var dash = s.LastIndexOf('\\');
                        return s.Substring(dash + 1, s.LastIndexOf('.') - dash - 1);
                    }
                    catch
                    {
                        return null;
                    }
                }
            }).OfType<string>().Where(x => x.Length > 0).Append("explorer").ToHashSet(StringComparer.InvariantCultureIgnoreCase);

        private readonly object _operationLock = new();

        private readonly Dictionary<string, PerfCounterEntry> _perfCounterBuffer = new(StringComparer.OrdinalIgnoreCase);

        private bool _retry;
        private volatile SkipCurrentLevel _skipLevel;
        private Thread _worker;

        public BulkUninstallEntry(ApplicationUninstallerEntry uninstallerEntry, bool isSilentPossible,
            UninstallStatus startingStatus)
        {
            CurrentStatus = startingStatus;
            IsSilentPossible = isSilentPossible;
            UninstallerEntry = uninstallerEntry;
        }

        public Exception CurrentError { get; private set; }

        // A temporary queue-wide pause must not undo an independent pause, skip or completion.
        private volatile UninstallStatus _status;
        internal volatile bool QueuePaused;

        public UninstallStatus CurrentStatus
        {
            get
            {
                var status = _status;
                return QueuePaused && status == UninstallStatus.Waiting ? UninstallStatus.Paused : status;
            }
            private set => _status = value;
        }

        public bool Finished { get; private set; }

        public int Id { get; internal set; }

        public bool IsRunning
        {
            get
            {
                lock (_operationLock)
                    return _worker != null && _worker.IsAlive;
            }
        }

        public bool IsSilentPossible { get; set; }

        public ApplicationUninstallerEntry UninstallerEntry { get; }

        private static void KillProcesses(IEnumerable<Process> processes)
        {
            foreach (var process in processes)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                }
                catch (Win32Exception)
                {
                }
            }
        }

        public void Reset()
        {
            lock (_operationLock)
            {
                if (IsRunning) return;
                CurrentError = null;
                _skipLevel = SkipCurrentLevel.None;
                _retry = false;
                Finished = false;
                CurrentStatus = UninstallStatus.Waiting;
            }
        }

        public bool CanRunInteractively =>
            (CurrentStatus is UninstallStatus.Waiting or UninstallStatus.Failed or UninstallStatus.Skipped) && !IsRunning;

        public bool TryQueueInteractive()
        {
            lock (_operationLock)
            {
                if (!CanRunInteractively) return false;
                // The alternate NSIS launch copies the uninstaller to a temporary directory.
                // Use it only after a failed interactive attempt and an explicit retry.
                var alternate = CurrentStatus == UninstallStatus.Failed && !IsSilentPossible &&
                    UninstallerEntry.UninstallerKind == UninstallerType.Nsis;
                IsSilentPossible = false;
                Reset();
                _retry = alternate;
                return true;
            }
        }

        internal bool UseQuietCommand(RunUninstallerOptions options) =>
            options.PreferQuiet && IsSilentPossible && UninstallerEntry.QuietUninstallPossible &&
            UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus);

        internal bool UseAlternateNsisLaunch(RunUninstallerOptions options) =>
            _retry && !options.Simulate && !IsSilentPossible && UninstallerEntry.UninstallerKind == UninstallerType.Nsis;

        // Detection can disappear before dispatch, but no uninstaller returned a success code.
        internal bool FinishIfAlreadyMissing(RunUninstallerOptions options, bool registrationMissing,
            Func<Guid, bool> msiMissing)
        {
            if (!registrationMissing)
            {
                if (UninstallerEntry.UninstallerKind != UninstallerType.Msiexec ||
                    UninstallerEntry.BundleProviderKey == Guid.Empty)
                    return false;

                var command = UseQuietCommand(options)
                    ? UninstallerEntry.QuietUninstallString
                    : UninstallerEntry.UninstallString;
                if (!ApplicationEntryTools.PathPointsToMsiExec(command) || !msiMissing(UninstallerEntry.BundleProviderKey))
                    return false;
            }

            CurrentError = null;
            CurrentStatus = UninstallStatus.Unconfirmed;
            Finished = true;
            return true;
        }

        internal void RunUninstaller(RunUninstallerOptions options)
        {
            lock (_operationLock)
            {
                if (Finished || IsRunning || CurrentStatus != UninstallStatus.Waiting)
                    return;

                if (FinishIfAlreadyMissing(options, UninstallerEntry.IsRegistryKeyDefinitelyMissing(),
                        MsiProduct.IsMissing))
                    return;

                CurrentError = null;
                CurrentStatus = UninstallStatus.Uninstalling;

                try
                {
                    _worker = new Thread(UninstallThread) { Name = "RunBulkUninstall_Worker", IsBackground = false };
                    _worker.Start(options);
                }
                catch
                {
                    CurrentStatus = UninstallStatus.Failed;
                    Finished = true;
                    throw;
                }
            }
        }

        public void SkipWaiting(bool terminate)
        {
            lock (_operationLock)
            {
                if (Finished)
                    return;

                if (!IsRunning)
                {
                    if (CurrentStatus is UninstallStatus.Waiting or UninstallStatus.Paused)
                    {
                        CurrentError = new OperationCanceledException(Localisation.ManagerError_Skipped);
                        CurrentStatus = UninstallStatus.Skipped;
                        Finished = true;
                    }
                    return;
                }


                if (CurrentStatus == UninstallStatus.Uninstalling &&
                    UninstallerEntry.UninstallerKind == UninstallerType.Msiexec &&
                    !terminate)
                    return;

                _skipLevel = terminate ? SkipCurrentLevel.Terminate : SkipCurrentLevel.Skip;
            }
        }





        public void ForceFinished()
        {
            lock (_operationLock)
            {
                if (IsRunning || CurrentStatus is UninstallStatus.Protected or UninstallStatus.Unconfirmed)
                    return;
                CurrentError = null;
                CurrentStatus = UninstallStatus.Completed;
                Finished = true;
            }
        }

        private bool TestUninstallerForStalls(UninstallProcessWatch watch)
        {
            var childProcessNames = SafeGetProcessNames(watch.Processes).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var perfCounterEntry in _perfCounterBuffer.ToList())
            {
                if (!childProcessNames.Contains(perfCounterEntry.Key))
                {
                    _perfCounterBuffer.Remove(perfCounterEntry.Key);
                    perfCounterEntry.Value.Dispose();
                }
            }

            foreach (var childProcessName in childProcessNames)
            {
                if (_perfCounterBuffer.ContainsKey(childProcessName)) continue;
                PerformanceCounter[] perfCounters = null;
                try
                {
                    perfCounters = new[]
                    {
                        new PerformanceCounter("Process", "% Processor Time", childProcessName, true),
                        new PerformanceCounter("Process", "IO Data Bytes/sec", childProcessName, true)
                    };

                    _perfCounterBuffer.Add(childProcessName, new PerfCounterEntry(
                        perfCounters, new[] { perfCounters[0].NextSample(), perfCounters[1].NextSample() }));
                }
                catch
                {

                    if (perfCounters != null && perfCounters.Length == 2)
                    {
                        perfCounters[0].Dispose();
                        perfCounters[1].Dispose();
                    }
                }
            }


            if (watch.WaitForLauncherExit(1100)) return false;
            // Missing counters and duplicate process names make the idle sample ambiguous.
            if (childProcessNames.Count != watch.Processes.Count || _perfCounterBuffer.Count != childProcessNames.Count)
                return false;

            bool? anyWorking = null;

            foreach (var perfCounterEntry in _perfCounterBuffer.ToList())
            {
                try
                {
                    var new0 = perfCounterEntry.Value.Counter[0].NextSample();
                    var new1 = perfCounterEntry.Value.Counter[1].NextSample();
                    var c0 = CounterSample.Calculate(perfCounterEntry.Value.Sample[0], new0);
                    var c1 = CounterSample.Calculate(perfCounterEntry.Value.Sample[1], new1);
                    perfCounterEntry.Value.Sample[0] = new0;
                    perfCounterEntry.Value.Sample[1] = new1;

                    Debug.WriteLine("CPU " + c0 + "%, IO " + c1 + "B");


                    if (c0 <= 1 && c1 <= 10240)
                    {
                        anyWorking = false;
                    }
                    else
                    {
                        anyWorking = true;
                        break;
                    }
                }
                catch
                {
                    perfCounterEntry.Value.Dispose();
                    _perfCounterBuffer.Remove(perfCounterEntry.Key);
                }
            }


            return anyWorking == false && _perfCounterBuffer.Count == childProcessNames.Count;
        }

        private void UninstallThread(object parameters)
        {
            var options = parameters as RunUninstallerOptions;
            Debug.Assert(options != null, "options != null");

            Exception error = null;
            int? exitCode = null;
            var quiet = UseQuietCommand(options);
            var isVendor = UninstallerEntry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus;
            try
            {
                var processSnapshot = UninstallProcessWatch.CaptureRunningIds();
                if (_skipLevel != SkipCurrentLevel.None || options.Owner.Aborted)
                    throw new OperationCanceledException();

                using (var uninstaller = UninstallerEntry.RunUninstaller(quiet, options.Simulate, !UseAlternateNsisLaunch(options)))
                {
                    if (uninstaller == null) return;

                    if (quiet)
                    {
                        try
                        {
                            uninstaller.PriorityClass = ProcessPriorityClass.BelowNormal;
                        }
                        catch
                        {

                        }
                    }

                    var checkCounters = quiet && options.AutoKillStuckQuiet;

                    using var watch = new UninstallProcessWatch(uninstaller, processSnapshot, NamesOfIgnoredProcesses);
                    int[] previousWatchedProcessIds = { };

                    var idleCounter = 0;

                    while (true)
                    {
                        if (_skipLevel == SkipCurrentLevel.Skip)
                            break;

                        if (!watch.Refresh(isVendor, UninstallerEntry.InstallLocation)) break;

                        if (!watch.ObservationOnly && quiet && options.Owner.QuietAutomationEnabled && !_retry)
                        {

                            if (!UninstallerEntry.QuietUninstallerIsCLI() && !UninstallerEntry.QuietUninstallString
                                .Contains(UninstallToolsGlobalConfig.AssemblyLocation, StringComparison.OrdinalIgnoreCase))
                            {
                                var processIds = SafeGetProcessIds(watch.Processes).ToArray();

                                options.Owner.SendProcessesToWatchToDeamon(processIds.Except(previousWatchedProcessIds));

                                previousWatchedProcessIds = processIds;
                            }
                        }



                        if (checkCounters && !watch.ObservationOnly)
                        {
                            if (TestUninstallerForStalls(watch))
                                idleCounter++;
                            else
                                idleCounter = 0;


                            if (idleCounter > 30)
                            {
                                KillProcesses(watch.Processes);
                                throw new IOException(Localisation.UninstallError_UninstallerTimedOut);
                            }
                        }
                        else watch.WaitForLauncherExit(1000);


                        if (_skipLevel == SkipCurrentLevel.Terminate)
                        {
                            // Never terminate system-wide MSI processes or unrelated applications.
                            if (!watch.ObservationOnly) KillProcesses(watch.Processes);
                            break;
                        }
                    }

                    if (_skipLevel == SkipCurrentLevel.None)
                        exitCode = uninstaller.ExitCode;
                }
            }
            catch (Exception ex)
            {
                error = ex;
                Trace.WriteLine(@$"Exception when uninstalling {UninstallerEntry.DisplayName}: {ex}");
            }
            finally
            {
                try
                {
                    _perfCounterBuffer.ForEach(x => x.Value.Dispose());
                }
                catch
                {

                }
                _perfCounterBuffer.Clear();
                CompleteAttempt(options, exitCode, error);
            }
        }

        internal void CompleteAttempt(RunUninstallerOptions options, int? exitCode, Exception error = null,
            Func<bool> registrationMissing = null, Func<Guid, bool> productMissing = null)
        {
            // Some launchers return zero when the user closes their UI without uninstalling.
            // Read outside the queue lock. Reboot-required results may defer removal of the key.
            var unverifiedRegistration = false;
            if (!options.Simulate && error == null && exitCode == 0)
            {
                try
                {
                    unverifiedRegistration = UninstallerEntry.IsRegistered &&
                        !(registrationMissing ?? UninstallerEntry.IsRegistryKeyDefinitelyMissing)();
                    if (!unverifiedRegistration && UninstallerEntry.UninstallerKind == UninstallerType.Msiexec &&
                        UninstallerEntry.BundleProviderKey != Guid.Empty)
                        unverifiedRegistration = !(productMissing ?? MsiProduct.IsMissing)(UninstallerEntry.BundleProviderKey);
                }
                catch (Exception ex)
                {
                    // A failed probe is not evidence of removal. Never authorize cleanup on it.
                    Trace.WriteLine(ex);
                    unverifiedRegistration = true;
                }
            }
            lock (_operationLock)
            {
                var kind = UninstallerEntry.UninstallerKind;
                var skipped = _skipLevel != SkipCurrentLevel.None || error is OperationCanceledException ||
                    error is Win32Exception { NativeErrorCode: 1223 } or FormatException { InnerException: Win32Exception { NativeErrorCode: 1223 } } ||
                    exitCode is 1223 or -1073741510 ||
                    kind == UninstallerType.Msiexec && exitCode == 1602 ||
                    kind == UninstallerType.Nsis && exitCode is 1 or 2 ||
                    kind == UninstallerType.SimpleDelete && exitCode == 1;
                _skipLevel = SkipCurrentLevel.None;

                UninstallStatus status;
                if (skipped)
                {
                    status = UninstallStatus.Skipped;
                    error = new OperationCanceledException(Localisation.ManagerError_Skipped);
                }
                else if (error != null)
                    status = UninstallStatus.Failed;
                else if (unverifiedRegistration || (!options.Simulate && exitCode == null) ||
                         (kind == UninstallerType.SimpleDelete && exitCode == FolderRemoval.PartialExitCode) ||
                         IsVendorHandoff(kind, exitCode, options.Simulate))
                    status = UninstallStatus.Unconfirmed;
                else if (exitCode is null or 0 ||
                         ((kind is UninstallerType.Msiexec or UninstallerType.Chocolatey) && exitCode is 1641 or 3010))
                    status = UninstallStatus.Completed;
                else if (kind != UninstallerType.SimpleDelete && !_retry && options.RetryFailedQuiet && UseQuietCommand(options) &&
                         exitCode is not (2 or 3 or 5 or 9009 or -2147024846))
                {
                    _retry = true;
                    status = UninstallStatus.Waiting;
                }
                else
                {
                    status = UninstallStatus.Failed;
                    error = new IOException(exitCode switch
                    {
                        2 => "The system cannot find the file specified. Indicates that the file can not be found in specified location.",
                        3 => "The system cannot find the path specified. Indicates that the specified path can not be found.",
                        5 => "Access is denied. Indicates that user has no access right to specified resource.",
                        9009 => "Program is not recognized as an internal or external command, operable program or batch file.",
                        -2147024846 => "0x80070032 - This app is part of Windows and cannot be uninstalled on a per-user basis.",
                        _ => Localisation.UninstallError_UninstallerReturnedCode + exitCode
                    });
                }

                CurrentError = error;
                Finished = status != UninstallStatus.Waiting;
                CurrentStatus = status;
            }
        }

        internal static bool IsVendorHandoff(UninstallerType kind, int? exitCode, bool simulated) =>
            !simulated && (kind is UninstallerType.Steam or UninstallerType.Oculus) &&
            exitCode is null or 0 or GameClient.UnconfirmedExitCode;

        private static IEnumerable<string> SafeGetProcessNames(IEnumerable<Process> processes)
        {
            return processes.Select(x =>
            {
                try
                {
                    return x.ProcessName;
                }
                catch
                {

                    return null;
                }
            }).Where(x => !string.IsNullOrEmpty(x));
        }

        private static IEnumerable<int> SafeGetProcessIds(IEnumerable<Process> processes)
        {
            return processes.Select(x =>
            {
                try
                {
                    x.Refresh();
                    if (x.MainWindowHandle == IntPtr.Zero)
                        return -1;

                    Debug.WriteLine("Process ID " + x.Id + " is running: " + !x.HasExited);
                    return x.Id;
                }
                catch
                {

                    return -1;
                }
            }).Where(x => x >= 0);
        }

        internal static bool IsInstalledExecutable(string directory, string filename) =>
            !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory) &&
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(directory)) != null &&
            PathTools.IsFilesystemPathInsideBasePath(directory, filename, false);

        private sealed class PerfCounterEntry : IDisposable
        {
            public PerfCounterEntry(PerformanceCounter[] counter, CounterSample[] sample)
            {
                Counter = counter;
                Sample = sample;
            }

            public PerformanceCounter[] Counter { get; }

            public CounterSample[] Sample { get; }

            public void Dispose()
            {
                foreach (var performanceCounter in Counter)
                {
                    performanceCounter?.Dispose();
                }
            }
        }

        internal sealed class RunUninstallerOptions
        {
            public RunUninstallerOptions(bool autoKillStuckQuiet, bool retryFailedQuiet, bool preferQuiet, bool simulate, BulkUninstallTask owner)
            {
                AutoKillStuckQuiet = autoKillStuckQuiet;
                RetryFailedQuiet = retryFailedQuiet;
                PreferQuiet = preferQuiet;
                Simulate = simulate;
                Owner = owner;
            }

            public bool AutoKillStuckQuiet { get; }

            public bool PreferQuiet { get; }

            public bool RetryFailedQuiet { get; }

            public bool Simulate { get; }

            public BulkUninstallTask Owner { get; }
        }

        internal enum SkipCurrentLevel
        {
            None = 0,
            Terminate,
            Skip
        }

        public void Pause()
        {
            lock (_operationLock)
            {
                if (_status == UninstallStatus.Waiting)
                    CurrentStatus = UninstallStatus.Paused;
            }
        }

        public void Resume()
        {
            lock (_operationLock)
            {
                if (_status == UninstallStatus.Paused)
                    CurrentStatus = UninstallStatus.Waiting;
            }
        }
    }
}