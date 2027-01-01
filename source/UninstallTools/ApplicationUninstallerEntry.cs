#nullable enable
using System;
using System.Globalization;
using Klocman;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Xml.Serialization;
using Klocman.IO;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using Microsoft.Win32;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Startup;

namespace UninstallTools
{
    public sealed class ApplicationUninstallerEntry
    {
        private sealed record CachedName(string Original, string Trimmed);
        private volatile CachedName? _cachedName;

        private sealed record Signature(X509Certificate2? Certificate, bool? Valid);
        private Signature? _signature;
        private object? _signatureLock;
        internal bool CertificateChecked => Volatile.Read(ref _signature) != null;
        internal bool? CertificateValid => Volatile.Read(ref _signature)?.Valid;

        [XmlIgnore]
        internal Uninstaller.PackageRemoval? Package { get; init; }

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
        public string PublisherTrimmed => StringTools.PublisherName(Publisher);

        // Discovery checks both modes once, without overwriting the original registration
        // or performing file I/O every time a row is painted.
        internal bool InteractiveCommandRejected { get; set; }
        internal bool QuietCommandRejected { get; set; }

        [XmlIgnore]
        public bool QuietUninstallPossible => !QuietCommandRejected && (CanGenerateMsiCommand ||
            (!string.IsNullOrWhiteSpace(QuietUninstallString) && !Junk.Finders.Drive.FactoryFile.RequiresProfilePrompt(this)));

        internal bool CanGenerateMsiCommand => UninstallerKind == UninstallerType.Msiexec &&
            BundleProviderKey != Guid.Empty && (string.IsNullOrWhiteSpace(DiscoveryCommand) ||
                MsiCommand.Targets(DiscoveryCommand, BundleProviderKey));

        // A quiet-only registration still identifies the executable for discovery and merging.
        // Never use this fallback for an interactive launch.
        internal string? DiscoveryCommand => string.IsNullOrWhiteSpace(UninstallString) ? QuietUninstallString : UninstallString;

        internal bool CanUninstallInteractively => UninstallPossible || CanGenerateMsiCommand;

        [XmlIgnore]
        [MemberNotNullWhen(true, nameof(UninstallString))]
        public bool UninstallPossible
        {
            get
            {
                if (InteractiveCommandRejected || string.IsNullOrWhiteSpace(UninstallString)) return false;
                // These commands are rebuilt from their own identities at launch.
                if (Package != null || CanGenerateMsiCommand || UninstallerKind is UninstallerType.StoreApp or
                    UninstallerType.Steam or UninstallerType.Oculus or UninstallerType.SimpleDelete) return true;
                var needsPrompt = Junk.Finders.Drive.FactoryFile.RequiresProfilePrompt(this);
                if (!needsPrompt && string.IsNullOrWhiteSpace(QuietUninstallString)) return true;
                if (!ProcessStartCommand.TryParse(UninstallString, out var normal)) return false;
                // Only trust the plain editor uninstaller. Do not try to strip vendor switches.
                if (needsPrompt && normal.Arguments.Length != 0) return false;
                return !ProcessStartCommand.TryParse(QuietUninstallString, out var silent) ||
                    !string.Equals(normal.Arguments, silent.Arguments, StringComparison.Ordinal) ||
                    !Uninstaller.UninstallManager.SameExecutable(normal.FileName, silent.FileName);
            }
        }

        [XmlElement("AboutUrl")]
        public string? WebsiteText { get; set; }

        public Guid BundleProviderKey { get; set; }

        public string? Comment { get; set; }

        // Sources supply a fallback. A stored note only overlays it for the current inventory.
        internal string FactoryNote { get; private set; } = string.Empty;
        internal string? StoredNote { get; set; }
        internal string? MergedNoteId { get; set; }

        [XmlIgnore]
        public string CustomNote
        {
            get => string.IsNullOrEmpty(StoredNote) ? FactoryNote : StoredNote;
            set { FactoryNote = value; StoredNote = null; }
        }

        public string? DisplayIcon
        {
            get;
            set => field = ApplicationEntryTools.ExtractFullFilename(value);
        }

        public string? DisplayVersion { get; set; }

        public FileSize EstimatedSize { get; set; }

        public DateTime InstallDate { get; set; }

        public string? InstallLocation
        {
            get;
            set
            {
                field = DirectoryPath(value);
                _locationSource = LocationSource.Explicit;
            }
        }

        private enum LocationSource { Explicit, Merged, Command }
        private LocationSource _locationSource;
        internal bool LocationFromCommand => _locationSource == LocationSource.Command;
        internal string? ConfirmedInstallLocation => _locationSource == LocationSource.Explicit ? InstallLocation : null;

        internal void InferInstallLocation(string? directory, bool fromCommand = false)
        {
            InstallLocation = directory;
            _locationSource = fromCommand ? LocationSource.Command : LocationSource.Merged;
        }

        public string? InstallSource
        {
            get;
            set => field = DirectoryPath(value);
        }

        public MachineType Is64Bit { get; set; }

        public bool IsProtected { get; set; }

        public bool IsRegistered { get; set; }

        public bool IsOrphaned { get; set; }

        public bool IsUpdate { get; set; }

        public bool IsValid { get; set; }

        public bool IsWebBrowser { get; set; }

        public string? ModifyPath { get; set; }

        public string? ParentKeyName { get; set; }

        public string? Publisher { get; set; }

        // Source values survive scans, even when a vendor supplies exactly the same
        // command as a previous suggestion. Derived values belong to one scan only.
        private (UninstallerType Kind, string? Command, string? Quiet) _source, _derived;

        internal bool HasGeneratedQuietCommand => _derived.Quiet != null &&
            UninstallerKind is UninstallerType.Nsis or UninstallerType.InnoSetup;

        internal bool CanUseQuietCommand(bool allowGenerated) =>
            (allowGenerated || !HasGeneratedQuietCommand) && QuietUninstallPossible;

        public UninstallerType UninstallerKind
        {
            get => _source.Kind != UninstallerType.Unknown ? _source.Kind : _derived.Kind;
            set
            {
                if (UninstallerKind != value) ResetDerivedCommands();
                _source.Kind = value;
                _derived.Kind = UninstallerType.Unknown;
            }
        }

        public string? UninstallString
        {
            get => _derived.Command ?? _source.Command;
            set
            {
                if (_source.Command == value && _derived.Command == null) return;
                _source.Command = value;
                ResetDerivedCommands(commandChanged: true);
            }
        }

        public string? QuietUninstallString
        {
            get => _derived.Quiet ?? _source.Quiet;
            set
            {
                if (_source.Quiet == value && _derived.Quiet == null) return;
                _source.Quiet = value;
                QuietCommandRejected = false;
                if (string.IsNullOrWhiteSpace(_source.Command))
                    ResetDerivedCommands(commandChanged: true);
                else
                    _derived.Quiet = null;
            }
        }

        internal void InferInstallerKind(UninstallerType kind) => _derived.Kind = kind;

        internal void GenerateCommands(string? command, string? quiet)
        {
            if (command != null)
            {
                _derived.Command = command;
                InteractiveCommandRejected = false;
                UninstallerFullFilename = ApplicationEntryTools.ExtractFullFilename(command);
            }
            if (quiet != null)
            {
                _derived.Quiet = quiet;
                QuietCommandRejected = false;
            }
        }

        // A factory may return the same object every time. Merging another source
        // into it would turn that source's fields into inputs of the next scan.
        internal ApplicationUninstallerEntry ForDiscovery()
        {
            var row = (ApplicationUninstallerEntry)MemberwiseClone();
            row.StoredNote = row.MergedNoteId = null;
            row.StartupEntries = [];
            row.BeginDiscovery();
            return row;
        }

        internal void BeginDiscovery()
        {
            ResetDerivedCommands();
            InteractiveCommandRejected = QuietCommandRejected = false;
        }

        private void ResetDerivedCommands(bool commandChanged = false)
        {
            if (LocationFromCommand) InstallLocation = null;
            var refreshPath = commandChanged || _derived.Command != null;
            if (_derived.Quiet != null) QuietCommandRejected = false;
            _derived = default;
            if (refreshPath)
            {
                InteractiveCommandRejected = false;
                UninstallerFullFilename = ApplicationEntryTools.ExtractFullFilename(DiscoveryCommand);
            }
        }

        internal void CopyCommandsFrom(ApplicationUninstallerEntry source)
        {
            _source = source._source;
            _derived = source._derived;
            InteractiveCommandRejected = source.InteractiveCommandRejected;
            QuietCommandRejected = source.QuietCommandRejected;
            UninstallerFullFilename = source.UninstallerFullFilename;
            UninstallerLocation = source.UninstallerLocation;
        }

        public string? GetCacheId()
        {
            if (!string.IsNullOrEmpty(CacheIdOverride))
                return CacheIdOverride;

            // Different hives and registry views can contain identical leaf names.
            if (!string.IsNullOrEmpty(RegistryPath))
                return "registry:" + RegistryPath.ToUpperInvariant();

            return !string.IsNullOrEmpty(RatingId) ? RatingId : FallbackId;
        }

        internal string? FallbackId => !string.IsNullOrEmpty(DisplayName) && !string.IsNullOrEmpty(InstallLocation)
            ? DisplayName + InstallLocation : null;

        public string? CacheIdOverride { get; set; }

        public string? RatingId
        {
            get => string.IsNullOrEmpty(field) ? RegistryKeyName : field;
            set;
        }

        public string? RegistryKeyName { get; set; }

        public string? RegistryPath { get; set; }

        [XmlIgnore]
        public IReadOnlyList<StartupEntryBase> StartupEntries { get; internal set; } = [];

        public bool HasStartups => StartupEntries.Count != 0;

        public bool SystemComponent { get; set; }

        public string? UninstallerFullFilename
        {
            get;
            set
            {
                field = value;
                UninstallerLocation = ApplicationEntryTools.ExtractDirectoryName(value);
            }
        }

        public string? UninstallerLocation { get; set; }

        internal string? CapturedRegistryRoot { get; set; }
        internal string? CapturedRegistryExecutable { get; set; }
        internal RegisteredAction? Registration { get; set; }
        internal Dictionary<string, Junk.Finders.Misc.ShortcutTarget>? InstallerLinks { get; set; }
        internal IReadOnlyList<Junk.Finders.Drive.FactoryFile> FactoryFiles { get; set; } = [];
        internal string? RawDisplayName { get; set; }

        internal Icon? IconBitmap { get; set; }

        [MemberNotNullWhen(true, nameof(InstallLocation))]
        public bool IsInstallLocationValid(IEnumerable<string> programFileRoots)
        {
            ArgumentNullException.ThrowIfNull(programFileRoots);
            if (string.IsNullOrWhiteSpace(InstallLocation))
                return false;
            return !programFileRoots.Any(x => PathTools.PathsEqual(x, InstallLocation));
        }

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

        internal string[]? SortedExecutables { get; set; }

        public IEnumerable<string> GetSortedExecutables()
        {
            if (SortedExecutables == null)
                return Enumerable.Empty<string>();
            var output = SortedExecutables.AsEnumerable();
            if (!string.IsNullOrEmpty(UninstallerFullFilename))
                output = output.OrderBy(x => x.Equals(UninstallerFullFilename, StringComparison.OrdinalIgnoreCase));
            return output;
        }

        public Uri? GetAboutUri()
        {
            var value = WebsiteText?.Trim();
            if (string.IsNullOrEmpty(value)) return null;
            if (value.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) value = "https://" + value;

            return Uri.TryCreate(value, UriKind.Absolute, out var link)
                && link is { Scheme: "https" or "http", UserInfo.Length: 0, Host.Length: > 0 } ? link : null;
        }

        public RegistryKey? OpenRegKey() =>
            string.IsNullOrWhiteSpace(RegistryPath) ? null : RegistryTools.OpenRegistryKey(RegistryPath);

        public bool RegKeyStillExists() => ReadRegistration(OpenRegKey) == true;

        public bool IsRegistryKeyDefinitelyMissing() => IsRegistered && ReadRegistration(OpenRegKey) == false;

        internal bool? ReadRegistration(Func<RegistryKey?> openKey)
        {
            if (string.IsNullOrWhiteSpace(RegistryPath)) return null;
            try
            {
                using var key = openKey();
                return key != null;
            }
            catch (Exception error) when (ExternalFailure.Path(error))
            {
                return null;
            }
        }

        public string ToLongString()
        {
            var date = InstallDate == default ? string.Empty : InstallDate.ToString("d", CultureInfo.CurrentCulture);
            return string.Create(CultureInfo.CurrentCulture,
                $"{DisplayName} | {Publisher} | {DisplayVersion} | {date} | {EstimatedSize} | {RegistryPath} | {UninstallerKind} | {UninstallString} | {QuietUninstallString} | {Comment}");
        }

        public override string ToString() => $"{DisplayName} | {Publisher} | {DisplayVersion} | {UninstallString} | {Comment}";

        private static string? DirectoryPath(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var path = value.Trim();
            if (path.Length >= 2 && path[0] is '"' or '\'' && path[0] == path[^1]) path = path[1..^1];
            if (path.Length == 0 || PathTools.HasInvalidPathCharacters(path)) return null;
            while (Path.EndsInDirectorySeparator(path))
            {
                var shorter = Path.TrimEndingDirectorySeparator(path);
                if (shorter.Length == path.Length) break;
                path = shorter;
            }
            return path;
        }
    }
}
