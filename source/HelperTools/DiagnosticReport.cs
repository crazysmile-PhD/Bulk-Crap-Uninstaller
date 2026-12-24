using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;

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

    internal DiagnosticReport(Exception? error, Version version, string logs, bool fatal = false,
        string? build = null, ActivityHistory? activity = null)
    {
        var timestamp = DateTime.UtcNow.ToString(DateFormat, CultureInfo.InvariantCulture);
        FileName = $"{Prefix}{timestamp}-{Guid.NewGuid():N}.zip";
        var history = (activity ?? ActivityHistory.Current).Describe();
        var origin = fatal ? "Application crash" : error == null ? "Manual report" : "Application error";
        var kind = error == null ? origin : ErrorKind(error);
        using var stack = new StringWriter(CultureInfo.InvariantCulture);
        var location = error == null ? null : WriteException(stack, error);
        var context = location ?? history.LastOrDefault();
        var title = $"[BCU {version}] {kind}" + (context == null ? "" : $" - {context}");

        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        output.WriteLine($"### {origin}");
        output.WriteLine();
        if (error != null)
        {
            output.WriteLine($"- Error {kind} (0x{error.HResult:X8})");
            if (error is Win32Exception native) output.WriteLine($"- Windows error {native.NativeErrorCode}");
            if (location != null) output.WriteLine($"- Location {location}");
        }
        if (history.Length > 0) output.WriteLine("- Recent actions " + string.Join(" → ", history));
        output.WriteLine($"- BCU {version}");
        if (Commit(build) is { } commit) output.WriteLine($"- Build {commit}");
        output.WriteLine($"- Windows {Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})");
        output.WriteLine($"- .NET {Environment.Version} ({RuntimeInformation.ProcessArchitecture})");
        output.WriteLine();
        output.WriteLine("<!-- Drag the selected ZIP here, then submit. GitHub receives files when you attach them. This issue is public. -->");
        Draft = new Uri(Issues + "/new?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(output.ToString()));

        output.WriteLine();
        output.Write(stack);
        DiagnosticLog.WriteRecent(output, logs);
        Contents = output.ToString();
    }

    // Build metadata can be supplied by a local build system. Accept commit IDs only.
    private static string? Commit(string? build)
    {
        if (string.IsNullOrEmpty(build)) return null;
        var separator = build.IndexOf('+', StringComparison.Ordinal);
        if (separator < 0 || build.Length - separator != 41) return null;
        var sha = build.AsSpan(separator + 1);
        foreach (var c in sha)
            if (!char.IsAsciiHexDigit(c)) return null;
        return sha[..12].ToString();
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
        // Open the browser first so Explorer can foreground the selected file.
        string? archive = null;
        string? failure = null;
        try
        {
            start(new ProcessStartInfo(Draft.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (Recoverable(ex))
        {
            failure = string.Join(Environment.NewLine, failure, ex.Message, Issues + "/new");
        }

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
            failure = string.Join(Environment.NewLine, failure, ex.Message, archive);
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

    private static string? WriteException(TextWriter output, Exception error)
    {
        string? location = null;
        Exception? current = error;
        for (var depth = 0; depth < 8 && current != null; depth++, current = current.InnerException)
        {
            if (depth > 0) output.WriteLine(FormattableString.Invariant($"{ErrorKind(current)} 0x{current.HResult:X8}"));
            var stack = new StackTrace(current, false);
            for (var i = 0; i < Math.Min(64, stack.FrameCount); i++)
            {
                var method = stack.GetFrame(i)?.GetMethod();
                if (method?.DeclaringType is { } type && IsBcu(type))
                {
                    var name = type.Name + "." + method.Name;
                    if (name.Length <= 80 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_'))
                        location ??= name;
                    output.WriteLine($"{type.Namespace}.{type.Name}.{method.Name}");
                }
            }
        }
        return location;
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
