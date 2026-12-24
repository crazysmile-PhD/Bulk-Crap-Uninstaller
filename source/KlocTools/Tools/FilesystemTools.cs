using System;
using System.IO;
using System.Reflection.PortableExecutable;

namespace Klocman.Tools;

internal static class FilesystemTools
{
    internal static MachineType CheckExecutableMachineType(string filename)
    {
        if (!filename.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return MachineType.Unknown;
        using var input = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var headers = new PEHeaders(input);
        if (headers.PEHeader == null) return MachineType.Unknown;
        return headers.CoffHeader.Machine switch
        {
            Machine.Amd64 => MachineType.X64,
            Machine.I386 => MachineType.X86,
            Machine.Arm64 or (Machine)0xA641 or (Machine)0xA64E => MachineType.ARM64,
            _ => MachineType.Unknown
        };
    }
}
