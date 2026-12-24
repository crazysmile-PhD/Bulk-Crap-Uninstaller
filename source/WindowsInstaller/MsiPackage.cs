using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Klocman.WindowsInstaller;

// Read only the cached package belonging to this product. Do not run actions,
// resolve install sources or build a machine-wide index of other products.
internal static class MsiPackage
{
    private const string ProductQuery = "SELECT `Value` FROM `Property` WHERE `Property` = 'ProductCode'";
    private const string ComponentQuery = "SELECT `ComponentId` FROM `Component` WHERE `ComponentId` IS NOT NULL";

    internal static bool IsCacheFile(string? path, string windows)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(windows)) return false;
        var directory = Path.Combine(windows, "Installer");
        return string.Equals(directory, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(path).Contains(':', StringComparison.Ordinal);
    }

    internal static IReadOnlyCollection<string> FindFiles(string product, string? path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (path == null || !IsCacheFile(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows))
            || !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            return [];
        if (NativeMethods.OpenDatabase(path, 0, out var database) != 0) return [];
        try
        {
            using (var identity = Query(database, ProductQuery, cancellationToken).GetEnumerator())
            {
                if (!identity.MoveNext() || !string.Equals(identity.Current, product, StringComparison.OrdinalIgnoreCase))
                    return [];
            }

            return ResolveFiles(product, Query(database, ComponentQuery, cancellationToken), ReadKeyPath, cancellationToken);
        }
        finally
        {
            _ = NativeMethods.CloseHandle(database);
        }
    }

    internal static IReadOnlyCollection<string> ResolveFiles(string product, IEnumerable<string> components,
        Func<string, string, string?> getPath, CancellationToken cancellationToken)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(component, "B", out var id) || id == Guid.Empty) continue;
            // The same component can be used by many products. Ask Windows about this pair.
            var path = getPath(product, component);
            // MSI also returns registry key paths (e.g. 02:\Software). They aren't files.
            if (!string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path) &&
                !path.StartsWith(@"\\", StringComparison.Ordinal) && !Path.EndsInDirectorySeparator(path))
                paths.Add(path);
        }
        return paths;
    }

    private static string? ReadKeyPath(string product, string component)
    {
        Span<char> buffer = stackalloc char[512];
        var length = buffer.Length;
        var state = NativeMethods.GetComponentPath(product, component, buffer, ref length);
        if (state == InstallState.MoreData && length is >= 512 and <= 32767)
        {
            buffer = new char[++length];
            state = NativeMethods.GetComponentPath(product, component, buffer, ref length);
        }
        return state == InstallState.Local && length > 0 && length < buffer.Length ? buffer[..length].ToString() : null;
    }

    private static IEnumerable<string> Query(uint database, string sql, CancellationToken cancellationToken)
    {
        if (NativeMethods.OpenView(database, sql, out var view) != 0) yield break;
        try
        {
            if (NativeMethods.ExecuteView(view, 0) != 0) yield break;
            var buffer = new char[39];
            while (NativeMethods.Fetch(view, out var record) == 0)
            {
                int length;
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    length = buffer.Length;
                    if (NativeMethods.GetString(record, 1, buffer, ref length) != 0 || length != 38) continue;
                }
                finally
                {
                    _ = NativeMethods.CloseHandle(record);
                }
                yield return new string(buffer, 0, length);
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(view);
        }
    }
}
