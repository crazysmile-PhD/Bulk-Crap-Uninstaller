// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Logger.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Diagnostics;
using System.IO;
using System.Linq.Expressions;
using NBug.Core.UI.Developer;
using NBug.Core.Util.Exceptions;
using NBug.Enums;

namespace NBug.Core.Util.Logging
{






















    internal static class Logger
    {
        [DebuggerStepThrough]
        static Logger()
        {
            if (Settings.WriteLogToDisk)
            {
                LogWritten +=
                    (message, category) =>
                        File.AppendAllText(Path.Combine(Settings.NBugDirectory, "NBug.log"),
                            category + ": " + message + Environment.NewLine);
            }
        }




        internal static event Action<string, LoggerCategory> LogWritten;

        [DebuggerStepThrough]
        internal static void Error(string message)
        {
            Write(message, LoggerCategory.NBugError);

            if (Settings.DisplayDeveloperUI)
            {
                using (var viewer = new InternalExceptionViewer())
                {
                    viewer.ShowDialog(new NBugRuntimeException(message));
                }
            }

            if (Settings.ThrowExceptions)
            {
                throw new NBugRuntimeException(message);
            }
        }

        [DebuggerStepThrough]
        internal static void Error(string message, Exception exception)
        {
            Write(message + Environment.NewLine + "Exception: " + exception, LoggerCategory.NBugError);

            if (Settings.DisplayDeveloperUI)
            {
                using (var viewer = new InternalExceptionViewer())
                {
                    viewer.ShowDialog(exception);
                }
            }

            if (Settings.ThrowExceptions)
            {
                throw new NBugRuntimeException(message, exception);
            }
        }

        [DebuggerStepThrough]
        internal static void Error<T>(Expression<Func<T>> propertyExpression, string message)
        {
            Write(message + " Misconfigured Property: " + ((MemberExpression) propertyExpression.Body).Member.Name,
                LoggerCategory.NBugError);

            if (Settings.DisplayDeveloperUI)
            {
                using (var viewer = new InternalExceptionViewer())
                {
                    viewer.ShowDialog(NBugConfigurationException.Create(propertyExpression, message));
                }
            }

            if (Settings.ThrowExceptions)
            {
                throw NBugConfigurationException.Create(propertyExpression, message);
            }
        }

        [DebuggerStepThrough]
        internal static void Info(string message)
        {
            Write(message, LoggerCategory.NBugInfo);
        }

        [DebuggerStepThrough]
        internal static void Trace(string message)
        {
            Write(message, LoggerCategory.NBugTrace);
        }

        [DebuggerStepThrough]
        internal static void Warning(string message)
        {
            Write(message, LoggerCategory.NBugWarning);
        }

        [DebuggerStepThrough]
        private static void Write(string message, LoggerCategory category)
        {
            System.Diagnostics.Trace.Write(message + Environment.NewLine, category.ToString());

            if (Settings.DisplayDeveloperUI)
            {

            }

            var handler = LogWritten;
            if (handler != null)
            {
                handler(message, category);
            }
        }
    }
}