using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;

namespace Klocman.WindowsInstaller;

// Read-only Windows Installer queries. A product represents one identifier, never a
// guessed display-name match. Product state must be fresh before and after removal.
internal sealed class MsiProduct
{
    private readonly Func<string, string, string?> _query;
    private readonly Dictionary<string, string?> _properties = new(StringComparer.Ordinal);

    internal MsiProduct(Guid id, Func<string, string, string?>? query = null)
    {
        Code = id.ToString("B").ToUpperInvariant();
        _query = query ?? ReadProperty;
    }

    internal string Code { get; }

    internal bool IsInstalled => NativeMethods.QueryProductState(Code) is InstallState.Installed or InstallState.Absent;

    internal static bool IsMissing(Guid id) =>
        id != Guid.Empty && NativeMethods.QueryProductState(id.ToString("B").ToUpperInvariant()) == InstallState.Unknown;

    // Read the product code embedded in an advertised link, even after uninstall.
    // Do not resolve the feature, trigger a repair or open the cached package.
    internal static Guid ShortcutProduct(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return Guid.Empty;
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) return ReadProduct(path);
        var read = new Task<Guid>(() => ReadProduct(path));
        ShortcutReads.Value.Add(read);
        return read.GetAwaiter().GetResult();
    }

    // Windows Installer returns ERROR_INSTALL_FAILURE for advertised shortcuts
    // on MTA workers. Share one lazy STA for console and background scans.
    private static readonly Lazy<BlockingCollection<Task<Guid>>> ShortcutReads = new(() =>
    {
        var reads = new BlockingCollection<Task<Guid>>(32);
        var worker = new Thread(() =>
        {
            foreach (var read in reads.GetConsumingEnumerable()) read.RunSynchronously(TaskScheduler.Default);
        }) { IsBackground = true, Name = "BCU shortcut reader" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return reads;
    });

    private static Guid ReadProduct(string path)
    {
        Span<char> product = stackalloc char[39];
        return NativeMethods.GetShortcutTarget(path, product, 0, 0) == 0 &&
               Guid.TryParseExact(product[..38], "B", out var id) ? id : Guid.Empty;
    }

    internal static IEnumerable<Guid> EnumerateProducts(CancellationToken cancellationToken)
    {
        var buffer = new char[39];
        for (var i = 0; ; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = NativeMethods.EnumProducts(i, buffer);
            if (result == NativeMethods.NoMoreItems) yield break;
            if (result != 0) throw new Win32Exception(result);
            if (Guid.TryParseExact(buffer.AsSpan(0, 38), "B", out var guid)) yield return guid;
        }
    }

    // One instance per product and scan. A missing property is a result too.
    internal string? GetProperty(string name)
    {
        lock (_properties)
        {
            if (!_properties.TryGetValue(name, out var value))
                _properties.Add(name, value = _query(Code, name));
            return value;
        }
    }

    private static string? ReadProperty(string product, string name)
    {
        Span<char> buffer = stackalloc char[512];
        var length = buffer.Length;
        var result = NativeMethods.GetProductInfo(product, name, buffer, ref length);
        if (result == NativeMethods.MoreData && length is >= 512 and <= 32767)
        {
            // ERROR_MORE_DATA excludes the terminator, input capacity includes it.
            buffer = new char[++length];
            result = NativeMethods.GetProductInfo(product, name, buffer, ref length);
        }
        return result == 0 && length > 0 && length < buffer.Length ? buffer[..length].ToString() : null;
    }

    internal static bool IsCacheFile(string? path, string windows)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(windows)) return false;
        var directory = Path.Combine(windows, "Installer");
        return string.Equals(directory, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(path).Contains(':', StringComparison.Ordinal);
    }

    internal X509Certificate2? GetCertificate()
    {
        var path = GetProperty("LocalPackage");
        return IsCacheFile(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows))
            ? ReadSignature(path!)
            : null;
    }

    internal static X509Certificate2? ReadSignature(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) return null;
        var length = 0;
        // With flags=0 Windows can return a signer even if the file digest is invalid.
        const int invalidHashIsFatal = 1;
        var result = NativeMethods.GetSignature(path, invalidHashIsFatal, out var context, 0, ref length);
        if (context == 0) return null;
        try
        {
            // The constructor duplicates the certificate context.
            return result == 0 ? new X509Certificate2(context) : null;
        }
        finally
        {
            _ = NativeMethods.CertFreeCertificateContext(context);
        }
    }

    internal static ProcessStartInfo CreateCommand(Guid product, bool modify, bool quiet)
    {
        if (product == Guid.Empty) throw new ArgumentException("The MSI product code is missing.", nameof(product));
        if (modify && quiet) throw new ArgumentException("Maintenance needs an interactive session.", nameof(quiet));
        var system = Environment.SystemDirectory;
        if (!Path.IsPathFullyQualified(system)) throw new DirectoryNotFoundException("Missing Windows system directory.");
        var start = new ProcessStartInfo(Path.Combine(system, "msiexec.exe")) { UseShellExecute = false };
        if (quiet) start.ArgumentList.Add("/qb");
        start.ArgumentList.Add((modify ? "/I" : "/X") + product.ToString("B"));
        if (quiet)
        {
            start.ArgumentList.Add("REBOOT=ReallySuppress");
            start.ArgumentList.Add("/norestart");
        }
        return start;
    }

    // Windows Installer stores GUIDs in the registry with the first three groups
    // reversed and the final eight bytes nibble-swapped. The conversion is its own inverse.
    internal static Guid PackGuid(Guid value)
    {
        Span<char> digits = stackalloc char[32];
        value.TryFormat(digits, out _, "N");
        digits[..8].Reverse();
        digits[8..12].Reverse();
        digits[12..16].Reverse();
        for (var i = 16; i < digits.Length; i += 2)
            (digits[i], digits[i + 1]) = (digits[i + 1], digits[i]);
        return Guid.ParseExact(digits, "N");
    }
}
