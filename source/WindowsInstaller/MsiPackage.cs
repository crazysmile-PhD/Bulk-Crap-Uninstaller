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
    private const string FileQuery = "SELECT `FileName`, `File`, `Component_` FROM `File`";
    private const string ComponentQuery =
        "SELECT `KeyPath`, `Component`, `ComponentId`, `Directory_`, `Attributes` FROM `Component` WHERE `ComponentId` IS NOT NULL AND `KeyPath` IS NOT NULL";

    internal static bool IsCacheFile(string? path, string windows)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(windows)) return false;
        var directory = Path.Combine(windows, "Installer");
        return string.Equals(directory, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(path).Contains(':', StringComparison.Ordinal);
    }

    internal static IReadOnlyCollection<string> FindComponents(string product, string? path, CancellationToken cancellationToken)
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
                if (!identity.MoveNext() || !string.Equals(Read(identity.Current, 1), product, StringComparison.OrdinalIgnoreCase))
                    return [];
            }

            return ResolveFiles(product, Components(database, cancellationToken), ReadKeyPath, cancellationToken);
        }
        finally
        {
            _ = NativeMethods.CloseHandle(database);
        }
    }

    // MsiGetComponentPath opens product state for every call. Large toolchains
    // have hundreds of thousands of components, most of them not executables.
    // Match the File key AND owning component in memory before querying Windows.
    internal readonly record struct Component(string Id, string Directory, bool Executable);

    private static IEnumerable<Component> Components(uint database, CancellationToken cancellationToken)
    {
        var executables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in Query(database, FileQuery, cancellationToken))
            if (HasExecutableName(row) && Read(row, 2) is { } file && Read(row, 3) is { } owner)
                executables.TryAdd(file, owner);

        foreach (var row in Query(database, ComponentQuery, cancellationToken))
        {
            const int registryKey = 4, odbc = 32;
            if ((NativeMethods.GetInteger(row, 5) & (registryKey | odbc)) != 0) continue;
            if (Read(row, 4) is { } directory && Read(row, 3) is { Length: 38 } id)
                yield return new Component(id, directory, MatchesKeyPath(row, executables));
        }
    }

    private static bool HasExecutableName(uint record)
    {
        Span<char> buffer = stackalloc char[256];
        var length = buffer.Length;
        return NativeMethods.GetString(record, 1, buffer, ref length) == 0 &&
               buffer[..length].EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesKeyPath(uint record, Dictionary<string, string> files)
    {
        Span<char> buffer = stackalloc char[73];
        var length = buffer.Length;
        return NativeMethods.GetString(record, 1, buffer, ref length) == 0 &&
               files.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(buffer[..length], out var owner) &&
               string.Equals(owner, Read(record, 2), StringComparison.Ordinal);
    }

    private static string? Read(uint record, uint field)
    {
        Span<char> buffer = stackalloc char[73]; // MSI Identifier is at most 72 characters.
        var length = buffer.Length;
        return NativeMethods.GetString(record, field, buffer, ref length) == 0 && length > 0
            ? buffer[..length].ToString() : null;
    }

    internal static IReadOnlyCollection<string> ResolveFiles(string product, IEnumerable<Component> components,
        Func<string, string, string?> getPath, CancellationToken cancellationToken)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var located = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (component, directory, executable) in components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // One installed file is enough to veto deletion of the containing
            // directory. Still resolve all executable keys for identification.
            if (!executable && located.Contains(directory)) continue;
            if (!Guid.TryParseExact(component, "B", out var id) || id == Guid.Empty) continue;
            // The same component can be used by many products. Ask Windows about this pair.
            var path = getPath(product, component);
            // MSI also returns registry key paths (e.g. 02:\Software). They aren't files.
            if (path is { Length: > 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
                Path.IsPathFullyQualified(path) && !path.AsSpan(2).Contains(':') &&
                !Path.EndsInDirectorySeparator(path) &&
                (!executable || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                paths.Add(path);
                located.Add(directory);
            }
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

    private static IEnumerable<uint> Query(uint database, string sql, CancellationToken cancellationToken)
    {
        if (NativeMethods.OpenView(database, sql, out var view) != 0) yield break;
        try
        {
            if (NativeMethods.ExecuteView(view, 0) != 0) yield break;
            while (NativeMethods.Fetch(view, out var record) == 0)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return record;
                }
                finally
                {
                    _ = NativeMethods.CloseHandle(record);
                }
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(view);
        }
    }
}
