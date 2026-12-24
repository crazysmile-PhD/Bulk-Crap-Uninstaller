using System;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

// Invoked only for the disposable, per-user package created by test-msi.ps1.
// Never accept a command line, package path or a product chosen by discovery.
internal static class InstallerProbe
{
    internal static int Verify(Guid id)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || id == Guid.Empty) return 2;
        var name = $"BCU-Fixture-{id:N}";
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name, "proof.txt");
        var product = new MsiProduct(id);
        if (!product.IsInstalled || !MsiProduct.EnumerateProducts(CancellationToken.None).Contains(id) ||
            product.GetProperty("InstalledProductName") != name || product.GetProperty("VersionString") != "1.2.3" ||
            !File.Exists(file) || File.ReadAllText(file) != id.ToString("D"))
            throw new InvalidDataException("The synthetic MSI identity or payload did not match.");
        if (!product.GetFiles(CancellationToken.None).Contains(file, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Could not resolve the fixture component through its local MSI package.");

        var entry = new ApplicationUninstallerEntry { BundleProviderKey = id, UninstallerKind = UninstallerType.Msiexec };
        var exit = entry.UninstallUsingMsi(MsiUninstallModes.QuietUninstall, simulate: false);
        if (exit != 0 || !MsiProduct.IsMissing(id) || File.Exists(file) ||
            MsiProduct.EnumerateProducts(CancellationToken.None).Contains(id))
            throw new InvalidOperationException($"The MSI fixture was not completely removed (exit {exit}).");
        return 0;
    }
}
