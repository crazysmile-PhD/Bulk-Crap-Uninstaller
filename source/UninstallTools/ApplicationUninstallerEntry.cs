/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Text;
using System.Xml.Serialization;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using Microsoft.Win32;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Startup;

namespace UninstallTools
{
    public class ApplicationUninstallerEntry
    {
        internal static readonly IEnumerable<string> CompanyNameEndTrimmers =
            new[] { "corp", "corporation", "limited", "inc", "incorporated" };

        // The effective name can change through RawDisplayName or its registry fallback.
        // Publish the input and derived value together for concurrent readers.
        private sealed record CachedName(string Original, string Trimmed);
#nullable enable annotations
        private volatile CachedName? _cachedName;
#nullable restore annotations

#nullable enable
        private sealed record Signature(X509Certificate2? Certificate, bool? Valid);
        private Signature? _signature;
        private object? _signatureLock;
        internal bool CertificateChecked => Volatile.Read(ref _signature) != null;
        internal bool? CertificateValid => Volatile.Read(ref _signature)?.Valid;
#nullable restore
        private string _ratingId;
        private string _installLocation;
        private string _installSource;
        private string _modifyPath;
        private string _displayIcon;
        private string _uninstallString;
        private string _uninstallerFullFilename;




        [XmlIgnore]
#nullable enable annotations
        internal Uninstaller.PackageRemoval? Package { get; init; }
#nullable restore annotations

        [AllowNull]
        public string DisplayName
        {
            get { return (string.IsNullOrEmpty(RawDisplayName) ? RegistryKeyName : RawDisplayName) ?? string.Empty; }
            set { RawDisplayName = value; }
        }

        [XmlIgnore]
        public string DisplayNameTrimmed
        {
            get
            {
                var name = DisplayName;
                var cached = _cachedName;
                if (cached != null && cached.Original == name) return cached.Trimmed;
                var trimmed = StringTools.StripStringFromVersionNumber(name);
                _cachedName = new CachedName(name, trimmed);
                return trimmed;
            }
        }

        [XmlIgnore]
        public string PublisherTrimmed => string.IsNullOrEmpty(Publisher)
            ? string.Empty
            : Publisher.Replace("(R)", string.Empty)
                .ExtendedTrimEndAny(CompanyNameEndTrimmers, StringComparison.CurrentCultureIgnoreCase);

        [XmlIgnore]
        public bool QuietUninstallPossible => !string.IsNullOrWhiteSpace(QuietUninstallString) ||
            CanGenerateMsiCommand;

        internal bool CanGenerateMsiCommand => UninstallerKind == UninstallerType.Msiexec &&
            BundleProviderKey != Guid.Empty && (!UninstallPossible || MsiCommand.Targets(UninstallString, BundleProviderKey));

        [XmlIgnore]
        public bool UninstallPossible => !string.IsNullOrEmpty(UninstallString);

#nullable enable annotations
        public string? AboutUrl { get; set; }
#nullable restore annotations




        public Guid BundleProviderKey { get; set; }

#nullable enable annotations
        public string? Comment { get; set; }
#nullable restore annotations

        [XmlIgnore]
        public string CustomNote { get; set; } = string.Empty;

#nullable enable annotations
        public string? DisplayIcon
        {
            get { return _displayIcon; }
            set { _displayIcon = CleanupPath(value, true); }
        }
#nullable restore annotations

        public string DisplayVersion { get; set; }

        public FileSize EstimatedSize { get; set; }

        public DateTime InstallDate { get; set; }

        public string InstallLocation
        {
            get { return _installLocation; }
            set { _installLocation = CleanupPath(value); }
        }

        public string InstallSource
        {
            get { return _installSource; }
            set { _installSource = CleanupPath(value); }
        }

        public MachineType Is64Bit { get; set; }




        public bool IsProtected { get; set; }




        public bool IsRegistered { get; set; }




        public bool IsOrphaned { get; set; }




        public bool IsUpdate { get; set; }





        public bool IsValid { get; set; }




        public bool IsWebBrowser { get; set; }

        public string ModifyPath
        {
            get { return _modifyPath; }
            set { _modifyPath = CleanupPath(value); }
        }

        public string ParentKeyName { get; set; }

        public string Publisher { get; set; }

        public string QuietUninstallString { get; set; }





#nullable enable annotations
        public string? GetCacheId()
#nullable restore annotations
        {
            if (!string.IsNullOrEmpty(CacheIdOverride))
                return CacheIdOverride;

            var rid = RatingId;
            if (!string.IsNullOrEmpty(rid))
                return rid;

            if (!string.IsNullOrEmpty(DisplayName) && !string.IsNullOrEmpty(InstallLocation))
                return DisplayName + InstallLocation;

            return null;
        }

        public string CacheIdOverride;

        public string RatingId
        {
            get
            {
                if (!string.IsNullOrEmpty(_ratingId))
                    return _ratingId;
                if (!string.IsNullOrEmpty(RegistryKeyName))
                    return RegistryKeyName;


                return null;
            }
            set { _ratingId = value; }
        }

        public string RegistryKeyName { get; set; }




        public string RegistryPath { get; set; }

        [XmlIgnore]
        public IEnumerable<StartupEntryBase> StartupEntries { get; set; }

        public bool HasStartups => StartupEntries != null && StartupEntries.Any();

        public bool SystemComponent { get; set; }

        public string UninstallerFullFilename
        {
            get { return _uninstallerFullFilename; }
            set
            {
                _uninstallerFullFilename = value;

                UninstallerLocation = ApplicationEntryTools.ExtractDirectoryName(UninstallerFullFilename)
                                      ?? UninstallerLocation ?? string.Empty;
            }
        }

        public UninstallerType UninstallerKind { get; set; }




        public string UninstallerLocation { get; set; }

        public string UninstallString
        {
            get { return _uninstallString; }
            set
            {
                _uninstallString = value;

                UninstallerFullFilename = ApplicationEntryTools.ExtractFullFilename(value)
                    ?? UninstallerFullFilename ?? string.Empty;
            }
        }

#nullable enable annotations
        internal string? RawDisplayName { get; set; }
#nullable restore annotations

        internal Icon IconBitmap { get; set; }




        public bool IsInstallLocationValid(IEnumerable<string> programFileRoots)
        {
            if (programFileRoots == null) throw new ArgumentNullException(nameof(programFileRoots));
            if (string.IsNullOrEmpty(InstallLocation?.Trim()))
                return false;
            return !programFileRoots.Any(x => PathTools.PathsEqual(x, InstallLocation));
        }













#nullable enable
        // The result belongs to this scan only. An application ID cannot identify a file's current contents.
        internal X509Certificate2? GetCertificate()
        {
            var signature = Volatile.Read(ref _signature) ??
                LazyInitializer.EnsureInitialized(ref _signature, ref _signatureLock, ReadSignature);
            return signature.Certificate;
        }

        private Signature ReadSignature()
        {
            var certificate = CertificateGetter.TryGetCertificate(this);
            if (certificate == null) return new(null, null);
            try { return new(certificate, certificate.Verify()); }
            catch (CryptographicException) { return new(certificate, false); }
        }
#nullable restore

        public Icon GetIcon()
        {
            return IconBitmap;
        }





        internal string[] SortedExecutables { get; set; }

        public IEnumerable<string> GetSortedExecutables()
        {
            if (SortedExecutables == null)
                return Enumerable.Empty<string>();
            var output = SortedExecutables.AsEnumerable();
            if (!string.IsNullOrEmpty(UninstallerFullFilename))
                output = output.OrderBy(x => x.Equals(UninstallerFullFilename, StringComparison.InvariantCultureIgnoreCase));
            return output;
        }

        public Uri GetAboutUri()
        {
            var value = AboutUrl?.Trim();
            if (string.IsNullOrEmpty(value)) return null;
            if (value.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) value = "https://" + value;

            return Uri.TryCreate(value, UriKind.Absolute, out var link)
                && link is { Scheme: "https" or "http", UserInfo.Length: 0, Host.Length: > 0 } ? link : null;
        }

        public RegistryKey OpenRegKey()
        {
            return RegistryPath != null ? RegistryTools.OpenRegistryKey(RegistryPath) : null;
        }








        public RegistryKey OpenRegKey(bool writable)
        {
            return RegistryTools.OpenRegistryKey(RegistryPath, writable);
        }





        public bool RegKeyStillExists() => ReadRegistration(OpenRegKey) == true;

        // An absent registration, an unreadable registration and a missing path are distinct.
        public bool IsRegistryKeyDefinitelyMissing() => IsRegistered && ReadRegistration(OpenRegKey) == false;

        internal bool? ReadRegistration(Func<RegistryKey> openKey)
        {
            if (string.IsNullOrWhiteSpace(RegistryPath)) return null;
            try
            {
                using var key = openKey();
                return key != null;
            }
            catch (SystemException)
            {
                return null;
            }
        }

        public string ToLongString()
        {
            var sb = new StringBuilder();
            sb.Append(DisplayName);
            sb.AppendFormat(" | {0}", Publisher);
            sb.AppendFormat(" | {0}", DisplayVersion);
            sb.AppendFormat(" | {0}", GetInstallDateString());
            sb.AppendFormat(" | {0}", EstimatedSize);
            sb.AppendFormat(" | {0}", RegistryPath);
            sb.AppendFormat(" | {0}", UninstallerKind);
            sb.AppendFormat(" | {0}", UninstallString);
            sb.AppendFormat(" | {0}", QuietUninstallString);
            sb.AppendFormat(" | {0}", Comment);

            return sb.ToString();
        }

        private string GetInstallDateString()
        {
            try
            {
                return DateTime.MinValue.Equals(InstallDate) ? string.Empty : InstallDate.ToShortDateString();
            }
            catch (SystemException)
            {
                return string.Empty;
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(DisplayName);
            sb.AppendFormat(" | {0}", Publisher);
            sb.AppendFormat(" | {0}", DisplayVersion);
            sb.AppendFormat(" | {0}", UninstallString);
            sb.AppendFormat(" | {0}", Comment);

            return sb.ToString();
        }

        private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();
        private static string CleanupPath(string path, bool isFilename = false)
        {
            if (string.IsNullOrEmpty(path)) return null;

            if (!isFilename)
            {

                // Preserve UNC prefixes and drive roots when normalizing directory values.
                var trimmed = path.Trim('"', ' ', '\'');
                if (Path.IsPathFullyQualified(trimmed))
                {
                    var root = Path.GetPathRoot(trimmed);
                    trimmed = trimmed.TrimEnd('\\', '/');
                    if (trimmed.Length < root.Length) trimmed = root;
                }
                else
                    trimmed = trimmed.Trim('\\', '/');

                if (!trimmed.ContainsAny(InvalidPathChars))
                    return trimmed;
            }

            try
            {
                path = ProcessStartCommand.Parse(path).FileName;
                if (!isFilename && path.Contains('.') && !Directory.Exists(path))
                    return Path.GetDirectoryName(path);
            }
            catch
            {

            }
            return path.TrimEnd('\\');
        }
    }
}
