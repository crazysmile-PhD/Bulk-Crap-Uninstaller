/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Linq;
using System.Security.Cryptography.X509Certificates;
using Klocman.WindowsInstaller;

#nullable enable

namespace UninstallTools.Factory.InfoAdders
{
    public static class CertificateGetter
    {
        internal static X509Certificate2? TryGetCertificate(ApplicationUninstallerEntry entry)
        {

            if (!entry.IsValid)
                return null;

            try
            {
                X509Certificate2? result = null;
                if (entry.SortedExecutables != null)
                    result = TryExtractCertificateHelper(entry.SortedExecutables);

                if (result == null && entry.UninstallerKind == UninstallerType.Msiexec)
                    result = new MsiProduct(entry.BundleProviderKey).GetCertificate();

                if (result == null && !string.IsNullOrEmpty(entry.UninstallerFullFilename))
                    result = TryExtractCertificateHelper(entry.UninstallerFullFilename);
                return result;
            }
            catch
            {

                return null;
            }
        }

        private static X509Certificate2? TryExtractCertificateHelper(params string[] fileNames)
        {
            foreach (var candidate in fileNames.Take(2))
            {
                try
                {
                    if (MsiProduct.ReadSignature(candidate) is { } certificate) return certificate;
                }
                catch
                {

                }
            }

            return null;
        }
    }
}