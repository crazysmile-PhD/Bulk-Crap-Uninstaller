using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Klocman;

// The preview, clipboard and ZIP share a single filtered snapshot.
internal sealed class DiagnosticReport
{
    internal const string Issues = "https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues";
    internal const int MaxBytes = 5 * 1024 * 1024;
    internal const int MaxReports = 5;
    private const string Prefix = "BCU-report-";
    private const string DateFormat = "yyyyMMdd-HHmmss-fffffff";
    private static readonly object Gate = new();

    internal string Preview { get; }
    private string FileName { get; }

    internal DiagnosticReport(Exception? error, Version version, string logs)
    {
        var timestamp = DateTime.UtcNow.ToString(DateFormat, CultureInfo.InvariantCulture);
        FileName = $"{Prefix}{timestamp}-{Guid.NewGuid():N}.zip";
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        output.WriteLine($"BCU {version}");
        output.WriteLine($"Windows {Environment.OSVersion.Version} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})");
        output.WriteLine($".NET {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture})");
        if (error != null) WriteException(output, error);
        output.WriteLine();
        DiagnosticLog.WriteRecent(output, logs);
        Preview = output.ToString();
    }

    internal void WriteZip(Stream destination)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
        using (var output = new StreamWriter(zip.CreateEntry("BCU-report.txt", CompressionLevel.Fastest).Open(), Encoding.UTF8))
            output.Write(Preview);
        if (file.Length > MaxBytes) throw new IOException();
        file.WriteTo(destination);
    }

    internal string Save(string localAppData)
    {
        if (!Path.IsPathFullyQualified(localAppData)) throw new IOException();
        var folder = Path.Combine(localAppData, "BCUninstaller", "Reports");
        lock (Gate)
        {
            if (FileSystemGuard.HasLink(folder)) throw new IOException();
            Directory.CreateDirectory(folder);
            var name = Path.Combine(folder, FileName);
            var partial = name + ".partial";
            using var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                WriteZip(file);
                file.Close();
                File.Move(partial, name);
            }
            catch
            {
                file.Close();
                File.Delete(partial);
                throw;
            }
            try { Trim(folder, name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A previous report can still be in use by the browser.
            }
            return name;
        }
    }

    private static string ErrorKind(Exception error)
    {
        var type = error.GetType();
        return type.Assembly == typeof(Exception).Assembly || type.Assembly == typeof(Win32Exception).Assembly ||
               IsBcu(type) ? type.Name : nameof(Exception);
    }

    private static bool IsBcu(Type type) => type.Assembly.GetName().Name is
        "BCUninstaller" or "KlocTools" or "Klocman" or "UninstallTools" or "HelperTools" or "BCU.WindowsInstaller"
        or "SimpleTreeMap" or "NetSettingBinder" or "PortableSettingsProvider" or "ModelList";

    private static void WriteException(TextWriter output, Exception error)
    {
        Exception? current = error;
        for (var depth = 0; depth < 8 && current != null; depth++, current = current.InnerException)
        {
            output.WriteLine(FormattableString.Invariant($"{ErrorKind(current)} 0x{current.HResult:X8}"));
            var stack = new StackTrace(current, false);
            for (var i = 0; i < Math.Min(64, stack.FrameCount); i++)
            {
                var method = stack.GetFrame(i)?.GetMethod();
                if (method?.DeclaringType is { } type && IsBcu(type))
                    output.WriteLine($"{type.Namespace}.{type.Name}.{method.Name}");
            }
        }
    }

    private static void Trim(string folder, string keep)
    {
        // Even if a third party copied files here, only our exact timestamp/GUID
        // format is eligible. Never remove the just-created file after a clock change.
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles(Prefix + "*.zip")
                     .Where(f => !string.Equals(f.FullName, keep, StringComparison.OrdinalIgnoreCase) &&
                                 IsReport(f.Name) && (f.Attributes & FileAttributes.ReparsePoint) == 0)
                     .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(MaxReports - 1))
            file.Delete();
    }

    private static bool IsReport(string name)
    {
        var start = Prefix.Length;
        var end = start + DateFormat.Length;
        return name.Length == end + 37 && name.StartsWith(Prefix, StringComparison.Ordinal) &&
               name.EndsWith(".zip", StringComparison.Ordinal) && name[end] == '-' &&
               DateTime.TryParseExact(name.AsSpan(start, DateFormat.Length), DateFormat, CultureInfo.InvariantCulture,
                   DateTimeStyles.None, out _) && Guid.TryParseExact(name.AsSpan(end + 1, 32), "N", out _);
    }
}
