/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

#nullable enable annotations

namespace Klocman
{
    internal sealed class LogWriter(string path) : StreamWriter(path, true, Encoding.UTF8)
    {
        private static LogWriter? _currentLogger;

        public static void WriteExceptionToLog(Exception ex)
        {
            if (ex == null) throw new ArgumentNullException(nameof(ex));
            WriteMessageToLog(ex.ToString());
        }




        public static void WriteMessageToLog(string message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));

            try
            {
                var location = CreateLogFilenameForAssembly(Assembly.GetCallingAssembly());
                var currentWriter = _currentLogger;
                using var temporaryWriter = currentWriter == null || !currentWriter.BaseStream.CanWrite
                    ? new StreamWriter(location, true)
                    : null;
                var writer = temporaryWriter ?? currentWriter!;
                writer.Write(DateTime.UtcNow.ToLongTimeString());
                writer.Write(" - ");
                writer.WriteLine(message);
            }
            catch (Exception ex)
            {
                Console.WriteLine(@"Failed to write to log file:\n" + ex);
            }
        }

        private static string CreateLogFilenameForAssembly(Assembly assembly)
        {
            var location = assembly.Location;
            if (location.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || location.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                location = location.Remove(location.Length - 4);
            location += ".log";
            return location;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                Disposed = true;
        }

        private bool Disposed { get; set; }






        public static LogWriter? StartLogging()
        {
            _currentLogger?.Dispose();

            var location = CreateLogFilenameForAssembly(Assembly.GetCallingAssembly());
            return _currentLogger = StartLogging(location);
        }





        private static LogWriter? StartLogging(string logPath)
        {
            try
            {

                var fileInfo = new FileInfo(logPath);
                if (fileInfo.Exists && fileInfo.Length > 1024 * 100)
                    fileInfo.Delete();


                var logWriter = new LogWriter(logPath);


                logWriter.WriteSeparator();
                logWriter.WriteLine("Application startup");
                logWriter.Flush();

                Console.SetOut(logWriter);
                Console.SetError(logWriter);

                Trace.Listeners.Add(new TextWriterTraceListener(logWriter));

                return logWriter;
            }
            catch (Exception ex)
            {

                Console.WriteLine(ex);
                return null;
            }
        }

        public void WriteSeparator()
        {
            if (Disposed) return;
            base.WriteLine("--------------------------------------------------");
        }

        public override void WriteLine(string? value)
        {
            if (Disposed) return;
            value = DateTime.UtcNow.ToLongTimeString() + " - " + value;
            base.WriteLine(value);
            base.Flush();
        }
    }
}