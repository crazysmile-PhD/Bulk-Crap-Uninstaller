using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Klocman;

// Build a GitHub issue draft from non-identifying fields. The browser URL is
// independent of the machine name, user ID, logs, file paths and exception messages.
internal sealed class DiagnosticReport
{
    internal const string Issues = "https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues";
    internal const int MaxBytes = 5 * 1024 * 1024;
    internal const int MaxReports = 5;
    private const string Prefix = "BCU-report-";
    private const string DateFormat = "yyyyMMdd-HHmmss-fffffff";
    private static readonly object Gate = new();

    internal Uri Draft { get; }
    private string Contents { get; }
    private string FileName { get; }

    internal DiagnosticReport(Exception? error, Version version, string logs)
    {
        var timestamp = DateTime.UtcNow.ToString(DateFormat, CultureInfo.InvariantCulture);
        FileName = $"{Prefix}{timestamp}-{Guid.NewGuid():N}.zip";
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        output.WriteLine($"BCU {version}");
        output.WriteLine($"Windows {Environment.OSVersion.Version} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})");
        output.WriteLine($".NET {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture})");
        var title = $"[BCU {version}] " + (error == null ? "Bug report" : ErrorKind(error));
        if (error != null) output.WriteLine(FormattableString.Invariant($"{ErrorKind(error)} 0x{error.HResult:X8}"));
        var body = "### What happened?\n\n\n### Steps to reproduce\n\n1. \n2. \n\n### Expected result\n\n\n" +
                   "### Environment\n\n" + output.ToString().Replace(Environment.NewLine, "  \n", StringComparison.Ordinal) +
                   "\n<!-- Review the ZIP before dragging it here. GitHub receives files when you attach them. This issue is public. -->";
        Draft = new Uri(Issues + "/new?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body));

        if (error != null) WriteException(output, error);
        output.WriteLine();
        DiagnosticLog.WriteRecent(output, logs);
        Contents = output.ToString();
    }

    private void WriteZip(Stream destination)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
        using (var output = new StreamWriter(zip.CreateEntry("BCU-report.txt", CompressionLevel.Fastest).Open(), Encoding.UTF8))
            output.Write(Contents);
        if (file.Length > MaxBytes) throw new IOException();
        file.WriteTo(destination);
    }

    // Try both destinations. A missing browser must not hide the ZIP, and a
    // read-only profile must not prevent the user from opening the draft.
    internal string? Open(string localAppData, Action<ProcessStartInfo> start)
    {
        string? archive = null;
        string? failure = null;
        try
        {
            archive = Save(localAppData);
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!Path.IsPathFullyQualified(windows)) throw new DirectoryNotFoundException();
            start(new ProcessStartInfo(Path.Combine(windows, "explorer.exe"), $"/select,\"{archive}\"")
                { UseShellExecute = false });
        }
        catch (Exception ex) when (Recoverable(ex))
        {
            failure = ex.Message + Environment.NewLine + archive;
        }

        try
        {
            start(new ProcessStartInfo(Draft.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (Recoverable(ex))
        {
            failure = string.Join(Environment.NewLine, failure, ex.Message, Issues + "/new");
        }
        return failure;
    }

    private static bool Recoverable(Exception ex) => ex is IOException or UnauthorizedAccessException or
        Win32Exception or InvalidOperationException or NotSupportedException;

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
            if (depth > 0) output.WriteLine(FormattableString.Invariant($"{ErrorKind(current)} 0x{current.HResult:X8}"));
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
