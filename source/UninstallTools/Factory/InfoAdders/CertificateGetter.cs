#nullable enable
using System;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Klocman.WindowsInstaller;

namespace UninstallTools.Factory.InfoAdders;

internal static class CertificateGetter
{
    internal static X509Certificate2? TryGetCertificate(ApplicationUninstallerEntry entry)
    {
        if (!entry.IsValid) return null;

        var files = entry.SortedExecutables;
        for (var i = 0; files != null && i < files.Length && i < 2; i++)
            if (ReadFile(files[i]) is { } signature) return signature;

        if (entry.UninstallerKind == UninstallerType.Msiexec)
        {
            if (!entry.CanGenerateMsiCommand) return null;
            try { return new MsiProduct(entry.BundleProviderKey).GetCertificate(); }
            catch (Exception ex) when (IsUnreadable(ex)) { return null; }
        }
        return entry.UninstallerKind is UninstallerType.Nsis or UninstallerType.InnoSetup or UninstallerType.InstallShield
            ? ReadFile(entry.UninstallerFullFilename) : null;
    }

    private static X509Certificate2? ReadFile(string? file)
    {
        if (string.IsNullOrWhiteSpace(file) || MsiCommand.IsHostName(file)) return null;
        try { return MsiProduct.ReadSignature(file); }
        catch (Exception ex) when (IsUnreadable(ex)) { return null; }
    }

    private static bool IsUnreadable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or CryptographicException or SecurityException or ArgumentException;
}
