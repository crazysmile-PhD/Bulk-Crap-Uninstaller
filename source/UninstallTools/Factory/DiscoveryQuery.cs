#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UninstallTools.Factory;

// Only for disposable queries that we start ourselves. Never run uninstallers through this path.
internal static class DiscoveryQuery
{
    internal static string? Read(ProcessStartInfo start, Encoding encoding, CancellationToken cancellationToken,
        bool optionalProbe = false, int timeoutSeconds = 120)
    {
        cancellationToken.ThrowIfCancellationRequested();
        start.UseShellExecute = false;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;
        start.StandardOutputEncoding = encoding;
        var name = Path.GetFileName(start.FileName);
        using var process = Process.Start(start) ?? throw new IOException($"Could not start {name}.");
        using var stdout = process.StandardOutput;
        using var stderr = process.StandardError;
        try
        {
            // Drain both pipes concurrently. EOF and process exit can occur in either order.
            var output = stdout.ReadToEndAsync();
            var completed = Task.WhenAll(output, stderr.BaseStream.CopyToAsync(Stream.Null), process.WaitForExitAsync());
            completed.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds), cancellationToken).GetAwaiter().GetResult();
            cancellationToken.ThrowIfCancellationRequested();
            return DiscoveryHelper.CheckOutput(name, process.ExitCode, output.GetAwaiter().GetResult(), optionalProbe);
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException($"{name} did not respond within {timeoutSeconds} seconds.", ex);
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (Exception ex) when (ex is Win32Exception or AggregateException)
                    {
                        Trace.WriteLine(ex);
                        if (!process.HasExited) process.Kill();
                    }
                    if (!process.WaitForExit(2000)) Trace.WriteLine($"Timed out stopping {name}.");
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                Trace.WriteLine(ex);
            }
        }
    }
}
