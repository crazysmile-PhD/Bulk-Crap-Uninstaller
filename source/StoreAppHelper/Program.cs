/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using Microsoft.Win32.Interop;

namespace StoreAppHelper;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0) return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
        HelperTools.SetupEncoding();
        return Run(args, AppManager.QueryApps, AppManager.UninstallApp, Console.Out, LogWriter.WriteExceptionToLog);
    }

    internal static int Run(string[] args, Func<IEnumerable<App>> queryApps, Action<string> uninstallApp,
        TextWriter output, Action<Exception> logException)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(queryApps);
        ArgumentNullException.ThrowIfNull(uninstallApp);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(logException);

        return StoreCommands.Run(args, queryApps, () =>
        {
            uninstallApp(args[1]);
            return (int)ResultWin32.ERROR_SUCCESS;
        }, output, logException, oculus: false);
    }
}
