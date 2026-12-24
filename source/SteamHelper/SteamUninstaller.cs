/* Copyright (c) 2017 Marcin Szeniak. Apache License Version 2.0. */
using System;
using System.Diagnostics;
using System.Globalization;
using Klocman;

namespace SteamHelper
{
    internal static class SteamUninstaller
    {
        public static int UninstallSteamApp(int appId, bool silent)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(appId);
            if (silent) throw new NotSupportedException("Steam requires an interactive uninstall.");
            return Handoff(appId, SteamInstallation.Instance.MainExecutableFilename, GameClient.Launch);
        }

        internal static int Handoff(int appId, string steamExecutable, Action<ProcessStartInfo> launch)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(appId);
            if (string.IsNullOrWhiteSpace(steamExecutable)) throw new ArgumentException("A Steam executable is required.", nameof(steamExecutable));
            if (launch == null) throw new ArgumentNullException(nameof(launch));
            var start = new ProcessStartInfo(steamExecutable) { UseShellExecute = false };
            start.ArgumentList.Add("steam://uninstall/" + appId.ToString(CultureInfo.InvariantCulture));
            launch(start);
            return GameClient.UnconfirmedExitCode;
        }
    }
}
