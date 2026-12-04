// --------------------------------------------------------------------------------------------------------------------
// <copyright file="UISelector.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using NBug.Core.Reporting.Info;
using NBug.Core.UI.Console;
using NBug.Core.UI.Custom;
using NBug.Core.UI.WinForms;
using NBug.Core.UI.WPF;
using NBug.Core.Util;
using NBug.Core.Util.Exceptions;
using NBug.Core.Util.Serialization;
using NBug.Enums;

namespace NBug.Core.UI
{




    internal static class UISelector
    {
        internal static UIDialogResult DisplayBugReportUI(ExceptionThread exceptionThread,
            SerializableException serializableException, Report report)
        {
            if (exceptionThread == ExceptionThread.Task)
            {

                return new UIDialogResult(ExecutionFlow.ContinueExecution, SendReport.Send);
            }
            if (Settings.UIMode == UIMode.Auto)
            {

                if (exceptionThread == ExceptionThread.UI_WinForms)
                {
                    return WinFormsUI.ShowDialog(UIMode.Minimal, serializableException, report);
                }
                if (exceptionThread == ExceptionThread.UI_WPF)
                {
                    return WPFUI.ShowDialog(UIMode.Minimal, serializableException, report);
                }
                if (exceptionThread == ExceptionThread.Main)
                {


                    switch (DiscoverUI())
                    {
                        case UIProvider.WinForms:
                            return WinFormsUI.ShowDialog(UIMode.Minimal, serializableException, report);

                        case UIProvider.WPF:
                            return WPFUI.ShowDialog(UIMode.Minimal, serializableException, report);

                        case UIProvider.Console:
                            return ConsoleUI.ShowDialog(UIMode.Minimal, serializableException, report);

                        case UIProvider.Custom:
                            return CustomUI.ShowDialog(UIMode.Minimal, serializableException, report);

                        default:
                            throw new NBugRuntimeException("UISelector.DiscoverUI() returned an invalid UI type.");
                    }
                }
                throw new NBugRuntimeException(string.Format("Parameter supplied for '{0}' is not valid.",
                    typeof (ExceptionThread).Name));
            }
            if (Settings.UIMode == UIMode.None)
            {

                if (Settings.ExitApplicationImmediately)
                {
                    return new UIDialogResult(ExecutionFlow.BreakExecution, SendReport.Send);
                }
                return new UIDialogResult(ExecutionFlow.ContinueExecution, SendReport.Send);
            }
            if (Settings.UIProvider == UIProvider.Console)
            {
                return ConsoleUI.ShowDialog(Settings.UIMode, serializableException, report);
            }
            if (Settings.UIProvider == UIProvider.WinForms)
            {
                return WinFormsUI.ShowDialog(Settings.UIMode, serializableException, report);
            }
            if (Settings.UIProvider == UIProvider.WPF)
            {
                return WPFUI.ShowDialog(Settings.UIMode, serializableException, report);
            }
            if (Settings.UIProvider == UIProvider.Custom)
            {
                return CustomUI.ShowDialog(UIMode.Minimal, serializableException, report);
            }
            if (Settings.UIProvider == UIProvider.Auto)
            {

                switch (DiscoverUI())
                {
                    case UIProvider.WinForms:
                        return WinFormsUI.ShowDialog(Settings.UIMode, serializableException, report);

                    case UIProvider.WPF:
                        return WPFUI.ShowDialog(Settings.UIMode, serializableException, report);

                    case UIProvider.Console:
                        return ConsoleUI.ShowDialog(Settings.UIMode, serializableException, report);

                    case UIProvider.Custom:
                        return CustomUI.ShowDialog(UIMode.Minimal, serializableException, report);

                    default:
                        throw new NBugRuntimeException("UISelector.DiscoverUI() returned an invalid UI type.");
                }
            }
            throw NBugConfigurationException.Create(() => Settings.UIProvider,
                "Parameter supplied for settings property is invalid.");
        }

        internal static void DisplayFeedbackUI()
        {
        }

        private static UIProvider DiscoverUI()
        {

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                switch (assembly.GetName().Name)
                {
                    case "System.Windows.Forms":
                        return UIProvider.WinForms;

                    case "PresentationFramework":
                        return UIProvider.WPF;
                }
            }


            foreach (var assembly in Settings.EntryAssembly.GetReferencedAssemblies())
            {
                switch (assembly.Name)
                {
                    case "System.Windows.Forms":
                        return UIProvider.WinForms;

                    case "PresentationFramework":
                        return UIProvider.WPF;
                }
            }


            return UIProvider.Console;
        }
    }
}