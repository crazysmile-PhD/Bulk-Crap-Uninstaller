/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Klocman;
using Microsoft.Win32.Interop;

namespace StoreAppHelper
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
                return (int)ResultWin32.ERROR_BAD_ARGUMENTS;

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

            if (args.Length == 1 && string.Equals(args[0], @"/query", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    foreach (var app in queryApps())
                        output.WriteLine(HelperTools.ObjectToConsoleOutput(app, CultureInfo.InvariantCulture));
                    return (int)ResultWin32.ERROR_SUCCESS;
                }
                catch (IOException ex)
                {
                    logException(ex);
                    return GetFailureCode(ex);
                }
                catch (Exception ex)
                {
                    logException(ex);
                    return (int)ResultWin32.ERROR_FUNCTION_FAILED;
                }
            }

            if (args.Length == 2 && string.Equals(args[0], @"/uninstall", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    uninstallApp(args[1]);
                    return (int)ResultWin32.ERROR_SUCCESS;
                }
                catch (IOException ex)
                {
                    return GetFailureCode(ex);
                }
                catch (Exception ex)
                {
                    logException(ex);
                    return (int)ResultWin32.ERROR_FUNCTION_FAILED;
                }
            }

            return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
        }

        private static int GetFailureCode(IOException exception)
        {
            var code = (int)HelperTools.ExtractHrefCode(exception);
            if (code != (int)ResultWin32.ERROR_SUCCESS) return code;
            return exception.HResult != 0 ? exception.HResult : (int)ResultWin32.ERROR_FUNCTION_FAILED;
        }
    }
}
