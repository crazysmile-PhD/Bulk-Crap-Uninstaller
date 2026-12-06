/* Copyright (c) 2017 Marcin Szeniak. Apache License Version 2.0. */
using System;
using System.Diagnostics;
using System.Globalization;

namespace SteamHelper
{
    internal static class SteamUninstaller
    {
        internal const int UnconfirmedExitCode = 0x40002001;

        public static int UninstallSteamApp(int appId, bool silent)
        {
            if (appId <= 0) throw new ArgumentOutOfRangeException(nameof(appId));
            if (silent) throw new NotSupportedException("Steam requires an interactive uninstall.");
            return Handoff(appId, SteamInstallation.Instance.MainExecutableFilename, start =>
            {
                using var process = Process.Start(start);
            });
        }

        internal static int Handoff(int appId, string steamExecutable, Action<ProcessStartInfo> launch)
        {
            if (appId <= 0) throw new ArgumentOutOfRangeException(nameof(appId));
            if (string.IsNullOrWhiteSpace(steamExecutable)) throw new ArgumentException("A Steam executable is required.", nameof(steamExecutable));
            if (launch == null) throw new ArgumentNullException(nameof(launch));
            var start = new ProcessStartInfo(steamExecutable) { UseShellExecute = false };
            start.ArgumentList.Add("steam://uninstall/" + appId.ToString(CultureInfo.InvariantCulture));
            launch(start);
            return UnconfirmedExitCode;
        }
    }
}
