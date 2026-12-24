/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;
using Klocman;

namespace StoreAppHelper
{
    internal static class AppManager
    {
        internal static void UninstallApp(string fullName)
        {
            if (!StorePackage.IsFullName(fullName))
                throw new ArgumentException("Invalid package full name.", nameof(fullName));
            var manager = new PackageManager();
            var package = manager.FindPackageForUser(string.Empty, fullName);
            if (package == null || !CanRemove(fullName, package.Id.FullName, package.SignatureKind,
                    package.IsFramework, package.IsBundle, package.IsResourcePackage, package.IsOptional))
                throw new InvalidOperationException("The selected package is missing, protected or has changed.");

            var operation = manager.RemovePackageAsync(fullName);
            var completion = new TaskCompletionSource<AsyncStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed += (_, status) => completion.TrySetResult(status);
            PackageUninstallResult.Complete(completion.Task.GetAwaiter().GetResult(), () => operation.GetResults(),
                () => operation.ErrorCode, () => operation.GetResults().ErrorText);
        }

        internal static bool CanRemove(string requested, string actual, PackageSignatureKind signature,
            bool framework, bool bundle, bool resource, bool optional) =>
            StorePackage.IsFullName(requested) && string.Equals(requested, actual, StringComparison.Ordinal) &&
            signature != PackageSignatureKind.System && !framework && !bundle && !resource && !optional;

        internal static IEnumerable<App> QueryApps()
        {
            // An empty SID is the current user. Never enumerate or remove other users' packages.
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUserWithPackageTypes(string.Empty, PackageTypes.Main))
            {
                var app = TryCreateAppFromPackage(package);
                if (app != null) yield return app;
            }
        }

        private static App? TryCreateAppFromPackage(Package package)
        {
            try
            {
                var status = package.Status;
                if (status.Disabled || status.NotAvailable) return null;
                var id = package.Id;
                var fullName = id.FullName;
                if (!StorePackage.IsFullName(fullName)) return null;
                var root = package.InstalledPath;
                if (string.IsNullOrWhiteSpace(root)) return null;
                var protect = !CanRemove(fullName, fullName, package.SignatureKind,
                    package.IsFramework, package.IsBundle, package.IsResourcePackage, package.IsOptional);

                // Windows resolves localized resources. Missing metadata must not hide an installed app.
                var name = id.Name;
                var publisher = string.Empty;
                string? logo = null;
                try { name = DisplayNameOrDefault(package.DisplayName, name); }
                catch (Exception ex) when (ExternalFailure.Deployment(ex)) { LogWriter.WriteExceptionToLog(ex); }
                try { publisher = DisplayNameOrDefault(package.PublisherDisplayName, publisher); }
                catch (Exception ex) when (ExternalFailure.Deployment(ex)) { LogWriter.WriteExceptionToLog(ex); }
                try { logo = ResolveLogo(root, package.Logo); }
                catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is UriFormatException)
                {
                    LogWriter.WriteExceptionToLog(ex);
                }
                return new App(fullName, name, publisher, logo, root, protect);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex))
            {
                LogWriter.WriteExceptionToLog(ex);
                return null;
            }
        }

        internal static string DisplayNameOrDefault(string? name, string fallback) =>
            string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)
                ? fallback : name;

        internal static string? ResolveLogo(string root, Uri? uri)
        {
            if (uri is not { IsAbsoluteUri: true } || !string.IsNullOrEmpty(uri.Host)) return null;
            if (uri.Scheme == "ms-appx")
                return ExtractDisplayIcon(root, Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')));
            if (!uri.IsFile || uri.IsUnc) return null;
            var local = uri.LocalPath;
            if (!Path.IsPathFullyQualified(local) || !Path.IsPathFullyQualified(root)) return null;
            var relative = Path.GetRelativePath(root, local);
            return ExtractDisplayIcon(root, relative);
        }

        private static bool IsLocalIcon(string path) => File.Exists(path) && !FileSystemGuard.HasLink(path);

        internal static string? ExtractDisplayIcon(string appDir, string? iconDir)
        {
            if (string.IsNullOrWhiteSpace(iconDir) || Path.IsPathRooted(iconDir) ||
                iconDir.Contains(':', StringComparison.Ordinal) || !Path.IsPathFullyQualified(appDir) ||
                !char.IsAsciiLetter(appDir[0]) || appDir[1] != ':') return null;
            try
            {
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
                var logo = Path.GetFullPath(Path.Combine(root, iconDir));
                var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
                if (!logo.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
                if (IsLocalIcon(logo)) return logo;
                var scaled = Path.ChangeExtension(logo, "scale-100.png");
                if (IsLocalIcon(scaled)) return scaled;
                var localized = Path.ChangeExtension(Path.Combine(root, "en-us", logo[prefix.Length..]), "scale-100.png");
                return IsLocalIcon(localized) ? localized : null;
            }
            catch (Exception ex) when (ExternalFailure.Path(ex)) { return null; }
        }
    }
}
