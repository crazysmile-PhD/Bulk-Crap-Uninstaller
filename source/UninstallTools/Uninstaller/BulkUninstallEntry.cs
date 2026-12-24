/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.WindowsInstaller;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Finders;
using UninstallTools.Properties;

namespace UninstallTools.Uninstaller
{
    public sealed class BulkUninstallEntry
    {
        private static readonly HashSet<string> NamesOfIgnoredProcesses =
            Factory.InfoAdders.WebBrowserMarker.Executables.Select(static file => Path.GetFileNameWithoutExtension(file))
                .Append("explorer").ToHashSet(StringComparer.OrdinalIgnoreCase);

        private readonly object _operationLock = new();

        private bool _retry;
        private volatile bool _stopWaiting;

        // Signal only after releasing the entry lock. Dispatch takes the queue
        // lock first and must never race an inverted lock order.
        internal event Action? Changed;

        public BulkUninstallEntry(ApplicationUninstallerEntry uninstallerEntry, bool isSilentPossible,
            UninstallStatus startingStatus)
        {
            CurrentStatus = startingStatus;
            IsSilentPossible = isSilentPossible;
            UninstallerEntry = uninstallerEntry;
        }

        public Exception? CurrentError { get; private set; }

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

        public bool IsRunning => _status == UninstallStatus.Uninstalling;

        public bool IsSilentPossible { get; set; }

        public ApplicationUninstallerEntry UninstallerEntry { get; }

        private void Reset()
        {
            lock (_operationLock)
            {
                if (IsRunning) return;
                CurrentError = null;
                _stopWaiting = false;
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
                IsSilentPossible = false;
                Reset();
            }
            Changed?.Invoke();
            return true;
        }

        internal bool UseQuietCommand(RunUninstallerOptions options) =>
            options.PreferQuiet && IsSilentPossible && UninstallerEntry.QuietUninstallPossible &&
            UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus);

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
                if (!UninstallerEntry.CanGenerateMsiCommand ||
                    !string.IsNullOrEmpty(command) && !MsiCommand.Targets(command, UninstallerEntry.BundleProviderKey) ||
                    !msiMissing(UninstallerEntry.BundleProviderKey))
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

                if (options.Simulate)
                {
                    CompleteAttempt(options, 0);
                    return;
                }
                if (FinishIfAlreadyMissing(options, UninstallerEntry.IsRegistryKeyDefinitelyMissing(),
                        MsiProduct.IsMissing))
                    return;

                CurrentError = null;
                CurrentStatus = UninstallStatus.Uninstalling;

                try
                {
                    new Thread(() => UninstallThread(options)) { Name = "BCU uninstaller" }.Start();
                }
                catch
                {
                    CurrentStatus = UninstallStatus.Failed;
                    Finished = true;
                    throw;
                }
            }
        }

        // A running installer owns its transaction, including rollback. Detach from non-MSI
        // launchers only. Do not kill a process, retry it or infer success after detaching.
        public bool CanSkip => CurrentStatus is UninstallStatus.Waiting or UninstallStatus.Paused ||
            (IsRunning &&
             UninstallerEntry.UninstallerKind != UninstallerType.Msiexec && !_stopWaiting);

        public void SkipWaiting()
        {
            lock (_operationLock)
            {
                if (Finished || !CanSkip) return;
                if (IsRunning)
                    _stopWaiting = true;
                else
                {
                    CurrentError = new OperationCanceledException(Localisation.ManagerError_Skipped);
                    CurrentStatus = UninstallStatus.Skipped;
                    Finished = true;
                }
            }
            Changed?.Invoke();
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
            Changed?.Invoke();
        }

        private void UninstallThread(RunUninstallerOptions options)
        {
            Exception? error = null;
            int? exitCode = null;
            try
            {
                if (options.Owner?.Aborted == true || _stopWaiting) return;
                var vendor = UninstallerEntry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus;
                var directory = UninstallerEntry.InstallLocation;
                var existing = vendor || string.IsNullOrEmpty(directory) ? [] : UninstallProcessWatch.CaptureRunningIds();
                if (options.Owner?.Aborted == true || _stopWaiting) return;

                if (UninstallerEntry.CanGenerateMsiCommand)
                {
                    new TargetedReferences().CaptureInstallerLinks(UninstallerEntry);
                    if (options.Owner?.Aborted == true || _stopWaiting) return;
                }
                using var launcher = UninstallerEntry.RunUninstaller(UseQuietCommand(options), simulate: false);
                if (launcher == null) return;
                using var watch = new UninstallProcessWatch(launcher, existing, NamesOfIgnoredProcesses);
                while (!_stopWaiting && watch.Refresh(vendor, directory))
                {
                    // Refresh descendants once a second. Wake immediately on process exit and
                    // check for a user's request to detach between short kernel waits.
                    for (var i = 0; i < 5 && !_stopWaiting; i++)
                        if (watch.WaitForExit(200)) break;
                }
                if (!_stopWaiting && launcher.HasExited) exitCode = launcher.ExitCode;
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex) ||
                ex is NoWayToUninstallException or OperationCanceledException or FormatException or InvalidDataException)
            {
                error = ex;
                Trace.WriteLine(@$"Exception when uninstalling {UninstallerEntry.DisplayName}: {ex}");
            }
            finally
            {
                CompleteAttempt(options, exitCode, error);
                Changed?.Invoke();
            }
        }

        internal void CompleteAttempt(RunUninstallerOptions options, int? exitCode, Exception? error = null,
            Func<bool>? registrationMissing = null, Func<Guid, bool>? productMissing = null)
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
                    if (!unverifiedRegistration && UninstallerEntry.Package is { } package)
                        unverifiedRegistration = !package.IsMissing();
                    if (!unverifiedRegistration && UninstallerEntry.UninstallerKind == UninstallerType.Msiexec &&
                        UninstallerEntry.BundleProviderKey != Guid.Empty)
                        unverifiedRegistration = !(productMissing ?? MsiProduct.IsMissing)(UninstallerEntry.BundleProviderKey);
                }
                catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is InvalidDataException)
                {
                    // A failed probe is not evidence of removal. Never authorize cleanup on it.
                    Trace.WriteLine(ex);
                    unverifiedRegistration = true;
                }
            }
            lock (_operationLock)
            {
                var kind = UninstallerEntry.UninstallerKind;
                var detached = _stopWaiting;
                var skipped = error is OperationCanceledException ||
                    error is Win32Exception { NativeErrorCode: 1223 } or FormatException { InnerException: Win32Exception { NativeErrorCode: 1223 } } ||
                    exitCode is 1223 or -1073741510 ||
                    kind == UninstallerType.Msiexec && exitCode == 1602 ||
                    kind == UninstallerType.Nsis && exitCode is 1 or 2 ||
                    kind == UninstallerType.SimpleDelete && exitCode == 1;
                _stopWaiting = false;

                UninstallStatus status;
                if (detached)
                {
                    status = UninstallStatus.Unconfirmed;
                    error = null;
                }
                else if (skipped)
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

        internal static bool IsInstalledExecutable(string directory, string filename) =>
            !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory) &&
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(directory)) != null &&
            PathTools.IsFilesystemPathInsideBasePath(directory, filename, false);

        internal sealed record RunUninstallerOptions(bool RetryFailedQuiet, bool PreferQuiet,
            bool Simulate, BulkUninstallTask? Owner);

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
                if (_status != UninstallStatus.Paused) return;
                CurrentStatus = UninstallStatus.Waiting;
            }
            Changed?.Invoke();
        }
    }
}