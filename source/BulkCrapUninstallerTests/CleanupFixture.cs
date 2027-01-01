#nullable enable
using System;
using System.IO;
using Klocman;

namespace BulkCrapUninstallerTests;

// RecoveryData examines every path component up to and including the temp root.
// A Windows random 8.3 suffix can look like .bak, .doc, etc. Keep all deliberate
// protected names below a neutral root, independently of the randomly chosen ID.
internal static class CleanupFixture
{
    internal static DirectoryInfo Create(string prefix) =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N")));

    private static DirectoryInfo? _scope;
    private static string? _tmp;
    private static string? _temp;

    internal static void Initialize()
    {
        // The test runner itself may supply a protected name. Only change the test
        // process environment, before RemovalLocations first captures the temp root.
        if (!RecoveryData.IsProtectedEntry(new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetTempPath()))))
            return;

        _tmp = Environment.GetEnvironmentVariable("TMP");
        _temp = Environment.GetEnvironmentVariable("TEMP");
        _scope = Create("bcu-fixtures-");
        Environment.SetEnvironmentVariable("TMP", _scope.FullName);
        Environment.SetEnvironmentVariable("TEMP", _scope.FullName);
    }

    internal static void Restore()
    {
        if (_scope == null) return;
        Environment.SetEnvironmentVariable("TMP", _tmp);
        Environment.SetEnvironmentVariable("TEMP", _temp);
        _scope.Delete();
        _scope = null;
    }
}
