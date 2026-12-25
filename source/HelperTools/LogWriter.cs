/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace Klocman;

internal sealed class LogWriter : IDisposable
{
    private static readonly object Gate = new();
    private static LogWriter? _active;
    // Console streams are borrowed. The session owns only its new file and listener.
    private readonly (TextWriter Output, TextWriter Error) _original = (Console.Out, Console.Error);
    private readonly TimestampWriter _file;
    private readonly TextWriterTraceListener _listener;

    // The entry assembly owns the log, even when a library reports the error.
    private static string LogPath => Path.Combine(AppContext.BaseDirectory,
        (Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName) + ".log");

    private LogWriter(string path)
    {
        var file = new FileInfo(path);
        if (file.Exists && file.Length > 100 * 1024) file.Delete();
        _file = new TimestampWriter(path);
        var writer = TextWriter.Synchronized(_file);
        _listener = new TextWriterTraceListener(writer);
        try
        {
            _file.WriteLine("Application startup");
            Trace.Listeners.Add(_listener);
            Console.SetOut(writer);
            Console.SetError(writer);
        }
        catch
        {
            Restore();
            throw;
        }
    }

    internal static void WriteExceptionToLog(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        WriteMessageToLog(exception.ToString());
    }

    internal static void WriteMessageToLog(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (Gate)
        {
            try
            {
                if (_active != null) _active._listener.WriteLine(message);
                else File.AppendAllText(LogPath, Timestamp() + message + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Standard output belongs to the helper query protocol.
                (_active?._original.Error ?? Console.Error).WriteLine(ex);
            }
        }
    }

    internal static LogWriter? StartLogging() => StartLogging(LogPath);

    internal static LogWriter? StartLogging(string path)
    {
        lock (Gate)
        {
            _active?.Dispose();
            try
            {
                return _active = new LogWriter(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex);
                return null;
            }
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (!ReferenceEquals(_active, this)) return;
            _active = null;
            Restore();
        }
    }

    private void Restore()
    {
        if (ReferenceEquals(Console.Out, _listener.Writer)) Console.SetOut(_original.Output);
        if (ReferenceEquals(Console.Error, _listener.Writer)) Console.SetError(_original.Error);
        Trace.Listeners.Remove(_listener);
        _listener.Writer = null;
        _listener.Dispose();
        _file.Dispose();
    }

    private static string Timestamp() => DateTime.UtcNow.ToString("HH:mm:ss - ", CultureInfo.InvariantCulture);

    private sealed class TimestampWriter(string path) : StreamWriter(path, true, Encoding.UTF8)
    {
        public override void WriteLine(string? value)
        {
            base.Write(Timestamp());
            base.WriteLine(value);
            Flush();
        }
    }
}
