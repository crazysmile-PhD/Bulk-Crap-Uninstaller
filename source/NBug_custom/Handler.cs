// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Handler.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.Interop;
using NBug.Core.Reporting;
using NBug.Core.UI;
using NBug.Core.Util;
using NBug.Core.Util.Logging;
using Dispatcher = NBug.Core.Submission.Dispatcher;

namespace NBug
{
    public static class Handler
    {
        static Handler()
        {

            if (!Settings.SkipDispatching)
            {
                new Dispatcher(Settings.DispatcherIsAsynchronous);
            }
        }







        public static ThreadExceptionEventHandler ThreadException
        {
            get
            {
                {
                    return ThreadExceptionHandler;
                }
            }
        }





        public static UnhandledExceptionEventHandler UnhandledException
        {
            get { return UnhandledExceptionHandler; }
        }







        private static void ThreadExceptionHandler(object sender, ThreadExceptionEventArgs e)
        {
            if (HandleOutdatedWindowsCrash(e.Exception)) return;
            if (HandleMissingApplicationFiles(e.Exception)) return;

            if (Settings.HandleExceptions)
            {
                Logger.Trace("Starting to handle a System.Windows.Forms.Application.ThreadException.");


                var executionFlow = new BugReport().Report(e.Exception, ExceptionThread.UI_WinForms);
                if (executionFlow == ExecutionFlow.BreakExecution)
                {
                    Environment.Exit(0);
                }
            }
        }







        private static void UnhandledExceptionHandler(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = (Exception)e.ExceptionObject;

            if (HandleOutdatedWindowsCrash(exception)) return;
            if (HandleMissingApplicationFiles(exception)) return;

            if (Settings.HandleExceptions)
            {
                Logger.Trace("Starting to handle a System.AppDomain.UnhandledException.");
                var executionFlow = new BugReport().Report(exception, ExceptionThread.Main);
                if (executionFlow == ExecutionFlow.BreakExecution)
                {
                    Environment.Exit(0);
                }
            }
        }

        private static bool HandleOutdatedWindowsCrash(Exception dnfe)
        {

            if (dnfe != null)
            {
                if (dnfe.Message.Contains(@"'api-ms-win-core-com-l1-1-0.dll'"))
                {
                    MessageBox.Show("It seems like you're running an unsupported version of Windows. Please make sure you have all of the latest Windows service packs and updates installed and try again.\n\n" +
                                    "If updating didn't help you may need to use an older version of BCUninstaller. Check the README.md file for more information.",
                                    "Unsupported Windows Version", MessageBoxButtons.OK, MessageBoxIcon.Error);

                    Environment.Exit((int)ResultWin32.ERROR_DLL_NOT_FOUND);
                    return true;
                }
            }

            return false;
        }

        private static bool HandleMissingApplicationFiles(Exception ex)
        {
            if (ex != null)
            {

                if (ex is AggregateException agex)
                {
                    foreach (var inner in agex.Flatten().InnerExceptions)
                    {
                        if (inner is FileNotFoundException or FileLoadException)
                        {
                            ex = inner;
                            break;
                        }
                    }
                }
                else if (ex is InvalidOperationException iopex && iopex.InnerException is not null)
                    ex = iopex.InnerException;


                if (ex is FileNotFoundException fnfex)
                    return Handle(fnfex.FileName);

                if (ex is FileLoadException flex)
                    return Handle(flex.FileName);
            }

            return false;


            bool Handle(string filename)
            {

                if (Regex.IsMatch(filename, @"^\w[\w\.]*, Version="))
                {
                    ShowMessage(filename.Split(',')[0]);
                    return true;
                }


                if (string.Equals(Path.GetDirectoryName(filename), NBug.Settings.NBugDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    ShowMessage(filename);
                    return true;
                }

                return false;
            }

            void ShowMessage(string filename)
            {
                MessageBox.Show("It seems like some of the BCUninstaller files are missing or inaccessible. " +
                                "Please make sure you have all of the BCUninstaller files in the same directory and " +
                                "that your antivirus or other software is not preventing BCU from running.\n\n" +
                                "Could not access file: " + filename,
                    "Missing or inaccessible BCUninstaller files", MessageBoxButtons.OK, MessageBoxIcon.Error);

                Environment.Exit((int)ResultWin32.ERROR_DLL_NOT_FOUND);
            }
        }
    }
}