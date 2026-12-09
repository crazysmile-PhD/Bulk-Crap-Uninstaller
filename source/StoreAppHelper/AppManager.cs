/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;
using Klocman;
using System.Xml;

namespace StoreAppHelper
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Preserve the existing public API.")]
    public static class AppManager
    {
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "The helper output is a fixed command-line protocol.")]
        public static void UninstallApp(string fullName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
            var packageManager = new PackageManager();
            var deploymentOperation = packageManager.RemovePackageAsync(fullName);
            var completion = new System.Threading.Tasks.TaskCompletionSource<AsyncStatus>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            deploymentOperation.Completed += (info, status) => completion.TrySetResult(status);
            Console.WriteLine($"Uninstalling \"{fullName}\"");
            var status = completion.Task.GetAwaiter().GetResult();
            PackageUninstallResult.Complete(status, () => deploymentOperation.GetResults(),
                () => deploymentOperation.ErrorCode, () => deploymentOperation.GetResults().ErrorText);
            Console.WriteLine(@"Uninstallation completed successfully");
        }

#nullable enable annotations
        public static IEnumerable<App> QueryApps()
        {
            var packageManager = new PackageManager();
            using var identity = WindowsIdentity.GetCurrent();
            var userSecurityId = identity.User?.Value;
            var packages = packageManager.FindPackagesForUserWithPackageTypes(userSecurityId, PackageTypes.Main);

            foreach (var package in packages)
            {
                if (
                    package.Status.Disabled || package.Status.NotAvailable)
                    continue;

                var result = TryCreateAppFromPackage(package);
                if (result != null)
                    yield return result;
            }
        }

        private static App? TryCreateAppFromPackage(Package package)
        {
            var manifestContents = TryGetAppManifest(package);
            if (manifestContents == null) return null;
            try
            {
                var installPath = package.InstalledLocation.Path;
                var externalPath = package.EffectiveLocation.Path.Equals(installPath, StringComparison.OrdinalIgnoreCase) ? null : package.EffectiveLocation.Path;

                var properties = ReadManifestProperties(manifestContents);
                var displayNameRes = properties.DisplayName;
                var displayNameExtracted = ExtractDisplayName(installPath, package.Id.Name, displayNameRes)
                                           ?? (externalPath != null ? ExtractDisplayName(externalPath, package.Id.Name, displayNameRes) : null);

                var logoPathRes = properties.Logo;
                var logoPathExtracted = ExtractDisplayIcon(installPath, logoPathRes)
                                         ?? (externalPath != null ? ExtractDisplayIcon(externalPath, logoPathRes) : null);

                var publisherDisplayNameRes = properties.PublisherDisplayName;
                var publisherDisplayNameExtracted = ExtractDisplayName(installPath, package.Id.Name, publisherDisplayNameRes)
                                           ?? (externalPath != null ? ExtractDisplayName(externalPath, package.Id.Name, publisherDisplayNameRes) : null);

                return new App(
                    fullName: package.Id.FullName,
                    displayName: FirstValidName(displayNameExtracted, displayNameRes, package.DisplayName) ?? package.InstalledLocation.DisplayName,
                    publisherDisplayName: FirstValidName(publisherDisplayNameExtracted, package.PublisherDisplayName) ?? "",
                    logo: logoPathExtracted,
                    installedLocation: installPath,
                    isProtected: package.SignatureKind == PackageSignatureKind.System);
            }
            catch (SystemException exception)
            {
                LogWriter.WriteExceptionToLog(exception);
                return null;
            }
        }

        internal static (string? DisplayName, string? PublisherDisplayName, string? Logo) ReadManifestProperties(string manifestContents)
        {
            var xmlDoc = new XmlDocument { XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(manifestContents), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            xmlDoc.Load(reader);
            var root = xmlDoc.DocumentElement;
            if (root == null) return (null, null, null);
            var nsmgr = new XmlNamespaceManager(xmlDoc.NameTable);
            nsmgr.AddNamespace("ns", root.NamespaceURI);
            var properties = root.SelectSingleNode("ns:Properties", nsmgr);
            return (properties?.SelectSingleNode("ns:DisplayName/text()", nsmgr)?.Value,
                properties?.SelectSingleNode("ns:PublisherDisplayName/text()", nsmgr)?.Value,
                properties?.SelectSingleNode("ns:Logo/text()", nsmgr)?.Value);
        }

        internal static string? FirstValidName(params string?[] names)
        {
            return names.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s) && !s.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase));
        }

        private static string? TryGetAppManifest(Package package)
        {
            try
            {
                var file = Path.Combine(package.InstalledLocation.Path, "AppxManifest.xml");
                if (!File.Exists(file)) return null;
                var manifestContents = File.ReadAllText(file);
                return string.IsNullOrWhiteSpace(manifestContents) ? null : manifestContents;
            }
            catch (SystemException exception)
            {
                LogWriter.WriteExceptionToLog(exception);
                return null;
            }
        }

        internal static string? ExtractDisplayIcon(string appDir, string? iconDir)
        {
            if (string.IsNullOrWhiteSpace(iconDir) || Path.IsPathRooted(iconDir) || !Path.IsPathFullyQualified(appDir)) return null;
            try
            {
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
                var logo = Path.GetFullPath(Path.Combine(root, iconDir));
                var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
                if (!logo.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
                if (File.Exists(logo)) return logo;
                var scaled = Path.ChangeExtension(logo, "scale-100.png");
                if (File.Exists(scaled)) return scaled;
                var localized = Path.ChangeExtension(Path.Combine(root, "en-us", iconDir), "scale-100.png");
                return File.Exists(localized) ? localized : null;
            }
            catch (SystemException) { return null; }
        }







        private static string? ExtractDisplayName(string appDir, string packageName, string? displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return null;
            if (!displayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return displayName;
            if (!Uri.TryCreate(displayName, UriKind.Absolute, out var uri))
                return null;

            var priPath = Path.Combine(appDir, "resources.pri");
            var resource = $"ms-resource://{packageName}/resources/{uri.Segments.Last()}";
            var name = NativeMethods.ExtractStringFromPriFile(priPath, resource)?.Trim();
            if (!string.IsNullOrEmpty(name))
                return name;

            var res = string.Concat(uri.Segments.Skip(1));
            resource = $"ms-resource://{packageName}/{res}";
            name = NativeMethods.ExtractStringFromPriFile(priPath, resource)?.Trim();
            if (!string.IsNullOrEmpty(name))
                return name;

            name = NativeMethods.ExtractStringFromPriFile(priPath, displayName)?.Trim();
            if (!string.IsNullOrEmpty(name))
                return name;

            return null;
        }

        private static class NativeMethods
        {
            [DllImport("shlwapi.dll", BestFitMapping = false, CharSet = CharSet.Unicode, ExactSpelling = true,
                SetLastError = false, ThrowOnUnmappableChar = true)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            private static extern int SHLoadIndirectString(string pszSource, [Out] char[] pszOutBuf, int cchOutBuf,
                IntPtr ppvReserved);

            internal static string? ExtractStringFromPriFile(string pathToPri, string resourceKey)
            {
                var sWin8ManifestString = $"@{{{pathToPri}? {resourceKey}}}";
                var outBuff = new char[1024];
                if (SHLoadIndirectString(sWin8ManifestString, outBuff, outBuff.Length, IntPtr.Zero) < 0) return null;
                var length = Array.IndexOf(outBuff, '\0');
                return new string(outBuff, 0, length >= 0 ? length : outBuff.Length);
            }
        }
#nullable restore annotations
    }
}
