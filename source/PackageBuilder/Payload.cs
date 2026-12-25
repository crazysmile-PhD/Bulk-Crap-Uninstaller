using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Klocman.WindowsInstaller;

namespace Bcu.Packaging;

internal static class Payload
{
    internal static void Include(InstallerDatabase db, string root, string working, Architecture architecture)
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [""] = "INSTALLDIR" };
        var list = new StringBuilder("""
            .Set CabinetNameTemplate=payload.cab
            .Set DiskDirectoryTemplate=.
            .Set MaxDiskSize=0
            .Set MaxCabinetSize=0
            .Set Cabinet=on
            .Set Compress=on
            .Set CompressionType=LZX
            .Set CompressionMemory=21
            """);
        var index = 0;
        // Both the cabinet and the File table must follow the same sequence.
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.GetRelativePath(root, file);
            var source = Path.GetRelativePath(working, file);
            if (!IsSafeSource(source)) throw new InvalidDataException($"Unsupported cabinet path: {source}");
            var version = Inspect(file, architecture);
            var main = path == BcuInstallation.Executable;
            var shortName = $"F{++index:D6}";
            var key = main ? "Application" : shortName;
            var component = main ? Guid.Parse(BcuInstallation.Component(architecture)) : ComponentId(architecture, path);
            db.File(key, DirectoryId(Path.GetDirectoryName(path)!), component, shortName + "|" + Path.GetFileName(file),
                checked((int)new FileInfo(file).Length), index, compressed: true, version);
            list.AppendLine().Append('"').Append(source).Append("\" ").Append(key);
        }

        var app = Path.Combine(root, BcuInstallation.Executable);
        db.Add("Icon", "Name,Data", BcuInstallation.Executable, new InstallerDatabase.Binary(app));
        BuildCabinet(list, working);
        db.Add("_Streams", "Name,Data", "payload.cab", new InstallerDatabase.Binary(Path.Combine(working, "payload.cab")));
        db.Add("Media", "DiskId,LastSequence,Cabinet", 1, index, "#payload.cab");
        Console.WriteLine($"Packaged {index} files for {architecture}.");

        string DirectoryId(string relative)
        {
            if (paths.TryGetValue(relative, out var existing)) return existing;
            var parent = DirectoryId(Path.GetDirectoryName(relative)!);
            var id = $"D{paths.Count}";
            db.Directory(id, parent, id + "|" + Path.GetFileName(relative));
            paths.Add(relative, id);
            return id;
        }
    }

    // Paths become quoted makecab input, never shell arguments or directives.
    internal static bool IsSafeSource(string source) => !string.IsNullOrEmpty(source) &&
        source.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '\\' or '_' or '-' or '+' or ' ');

    internal static Guid ComponentId(Architecture architecture, string relativePath)
    {
        // A file keeps its MSI identity across builds even when its sequence number changes.
        var name = $"BCUninstaller/{architecture}/{relativePath.ToUpperInvariant()}";
        return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 16));
    }

    private static string? Inspect(string file, Architecture architecture)
    {
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return null;
        using var input = File.OpenRead(file);
        using var reader = new PEReader(input);
        var machine = reader.PEHeaders.CoffHeader.Machine;
        var expected = architecture == Architecture.Arm64 ? Machine.Arm64 : Machine.Amd64;
        // Platform-neutral managed libraries also use a PE32 header.
        if (machine != expected &&
            !(machine == Machine.I386 && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
              reader.PEHeaders.CorHeader is { Flags: var flags } &&
              (flags & (CorFlags.ILOnly | CorFlags.Requires32Bit)) == CorFlags.ILOnly))
            throw new InvalidDataException($"Unexpected machine type {machine} in {file}");
        var info = FileVersionInfo.GetVersionInfo(file);
        return info.FileVersion == null ? null :
            $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}";
    }

    private static void BuildCabinet(StringBuilder list, string working)
    {
        File.WriteAllText(Path.Combine(working, "payload.ddf"), list.AppendLine().ToString(), Encoding.ASCII);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "makecab.exe"))
        {
            WorkingDirectory = working, UseShellExecute = false, ArgumentList = { "/V1", "/F", "payload.ddf" }
        };
        using var cabinet = Process.Start(start) ?? throw new IOException("Windows could not start MakeCab.");
        cabinet.WaitForExit();
        if (cabinet.ExitCode != 0) throw new IOException($"MakeCab failed with exit code {cabinet.ExitCode}.");
    }
}
