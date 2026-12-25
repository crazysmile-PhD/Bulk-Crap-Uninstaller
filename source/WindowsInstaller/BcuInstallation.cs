using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Klocman.WindowsInstaller;

// The package gives its main executable a stable component ID for each native
// architecture. Each upgrade can then have a fresh product code.
internal static class BcuInstallation
{
    internal const string Executable = "BCUninstaller.exe";

    internal static string Component(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "{77893D7F-DF5E-4522-8338-D9E6CFF8D5A1}",
        Architecture.Arm64 => "{92E8B434-F0CD-4A08-B87F-C1031D6246DD}",
        _ => throw new PlatformNotSupportedException()
    };

    // Two direct Windows Installer queries. A portable copy must never remove
    // another installation, even when their names and versions are identical.
    internal static Guid Find(string directory)
    {
        var component = Component(RuntimeInformation.ProcessArchitecture);
        Span<char> product = stackalloc char[39];
        if (NativeMethods.GetProductCode(component, product) != 0 ||
            !Guid.TryParseExact(product[..38], "B", out var code)) return Guid.Empty;

        const int machineContext = 4;
        const int localFile = 3;
        Span<char> path = stackalloc char[512];
        var length = path.Length;
        var state = NativeMethods.GetComponentPath(product, component, 0, machineContext, path, ref length);
        if (state == (int)InstallState.MoreData && length is >= 512 and < 32768)
        {
            path = new char[++length];
            state = NativeMethods.GetComponentPath(product, component, 0, machineContext, path, ref length);
        }
        return state == localFile && length > 0 && length < path.Length &&
               Matches(directory, path[..length]) ? code : Guid.Empty;
    }

    internal static bool Matches(string directory, ReadOnlySpan<char> registeredFile) =>
        registeredFile.Equals(Path.Combine(directory, Executable), StringComparison.OrdinalIgnoreCase);
}
