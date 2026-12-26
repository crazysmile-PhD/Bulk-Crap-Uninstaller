using System;
using System.Diagnostics;
using System.IO;
using System.Reflection.PortableExecutable;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class InstallerIdentity
{
    internal static bool Matches(string path, ApplicationUninstallerEntry target)
    {
        if (string.IsNullOrWhiteSpace(target.RawDisplayName) || string.IsNullOrWhiteSpace(target.Publisher))
            return false;
        var name = Path.GetFileName(path);
        if (!string.Equals(name, "setup.exe", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(name, "installer.exe", StringComparison.OrdinalIgnoreCase)) return false;

        return MatchesProduct(path, target);
    }

    internal static bool MatchesProduct(string path, ApplicationUninstallerEntry target)
    {
        if (string.IsNullOrWhiteSpace(target.RawDisplayName) || string.IsNullOrWhiteSpace(target.Publisher))
            return false;
        try
        {
            using var input = File.OpenRead(path);
            using var reader = new PEReader(input);
            var headers = reader.PEHeaders;
            if (headers.PEHeader == null || headers.IsDll ||
                (headers.CoffHeader.Characteristics & Characteristics.ExecutableImage) == 0) return false;

            var metadata = FileVersionInfo.GetVersionInfo(path);
            var product = metadata.ProductName?.Trim();
            return !string.IsNullOrEmpty(product) &&
                   string.Equals(metadata.CompanyName?.Trim(), target.Publisher.Trim(), StringComparison.OrdinalIgnoreCase) &&
                   (product.Equals(target.RawDisplayName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    product.Equals(target.DisplayNameTrimmed, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is BadImageFormatException or InvalidDataException)
        {
            return false;
        }
    }
}
