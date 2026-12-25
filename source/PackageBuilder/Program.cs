using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Bcu.Packaging;

internal static class Program
{
    private static void Main(string[] args)
    {
        var architecture = args switch
        {
            ["x64"] => Architecture.X64,
            ["arm64"] => Architecture.Arm64,
            _ => throw new ArgumentException("Choose x64 or arm64.")
        };
        var arch = args[0];

        var root = Path.GetFullPath(Path.Combine("bin", "publish", "win-" + arch));
        var version = AssemblyName.GetAssemblyName(Path.Combine(root, "BCUninstaller.dll")).Version!;
        var destination = Directory.CreateDirectory(Path.Combine("bin", "installer", "win-" + arch));
        var output = Path.Combine(destination.FullName, $"BCUninstaller_{version}_{arch}.msi");
        var working = destination.CreateSubdirectory(Guid.NewGuid().ToString("N"));
        try
        {
            var temp = Path.Combine(working.FullName, "setup.msi");
            using (var package = new InstallerDatabase(temp))
            {
                var msiVersion = version.ToString(3);
                package.Initialize("BCUninstaller", "Marcin Szeniak", msiVersion, Guid.NewGuid(), architecture, compressed: true);
                PackageLayout.Configure(package, msiVersion, architecture);
                Payload.Include(package, root, working.FullName, architecture);
                package.Commit();
            }
            File.Move(temp, output, overwrite: true);
            Console.WriteLine($"Created {output}");
        }
        finally { working.Delete(recursive: true); }
    }
}
