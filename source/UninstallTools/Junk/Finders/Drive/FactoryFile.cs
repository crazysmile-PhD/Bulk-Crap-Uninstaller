using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;
using static System.Environment;

namespace UninstallTools.Junk.Finders.Drive;

// Evidence is retained in memory for one uninstall. The profile must still contain
// the exact same file once the vendor uninstaller has finished and at removal.
internal sealed class FactoryFile : IJunkSource
{
    private readonly record struct Snapshot(FileSystemGuard.Identity Identity, string Digest);
    private readonly string _path;
    private readonly Snapshot _before;
    internal string Product { get; }
    internal string? DocumentsRoot { get; }
    public string CategoryName => Localisation.Junk_Drive_GroupName;

    private FactoryFile(string product, string path, Snapshot before, string? documentsRoot = null)
    {
        Product = product;
        _path = path;
        _before = before;
        DocumentsRoot = documentsRoot;
    }

    private static bool NotepadPlusPlus(ApplicationUninstallerEntry app) =>
        string.Equals(app.Publisher, "Notepad++ Team", StringComparison.OrdinalIgnoreCase) &&
        (app.DisplayName.Equals("Notepad++", StringComparison.OrdinalIgnoreCase) ||
         app.DisplayName.StartsWith("Notepad++ (", StringComparison.OrdinalIgnoreCase));

    // Notepad++ NSIS /S answers "No" to keeping the profile, including unsaved backups.
    internal static bool RequiresProfilePrompt(ApplicationUninstallerEntry app) =>
        NotepadPlusPlus(app) && app.UninstallPossible && app.UninstallerKind != UninstallerType.Msiexec;

    internal static void Capture(ApplicationUninstallerEntry app) =>
        Capture(app, GetFolderPath(SpecialFolder.ApplicationData), GetFolderPath(SpecialFolder.MyDocuments));

    internal static void Capture(ApplicationUninstallerEntry app, string roaming, string documents)
    {
        app.FactoryFiles = [];
        if (!app.IsRegistered || app.IsProtected || app.Package != null ||
            string.IsNullOrWhiteSpace(app.RegistryPath) || !RegistryRemoval.IsRegistration(app.RegistryPath) ||
            app.UninstallerLocation is not { } install || !WindowsCommands.IsDrivePath(install)) return;
        var files = new List<FactoryFile>();
        try
        {
            if (NotepadPlusPlus(app) && WindowsCommands.IsDrivePath(roaming))
                CaptureEditor(files, install, Path.Combine(roaming, "Notepad++"));
            else if (app.DisplayNameTrimmed.Equals("Audacity", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(app.Publisher, "Audacity Team", StringComparison.OrdinalIgnoreCase) &&
                     WindowsCommands.IsDrivePath(roaming))
                CaptureAudio(files, Path.Combine(roaming, "Audacity"), app.DisplayVersion);
            else if (app.DisplayName.Equals("ShareX", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(app.Publisher, "ShareX Team", StringComparison.OrdinalIgnoreCase) &&
                     WindowsCommands.IsDrivePath(documents))
                CaptureShareX(files, documents, app.DisplayVersion);
            app.FactoryFiles = files;
        }
        catch (Exception ex) when (ExternalFailure.Path(ex))
        {
            // An inaccessible profile must neither block the vendor nor broaden the deletion.
            Trace.WriteLine(ex);
        }
    }

    internal FileSystemJunk? Review(ApplicationUninstallerEntry app)
    {
        if (!Unchanged()) return null;
        var item = new FileSystemJunk(new FileInfo(_path), app, this);
        item.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        return item;
    }

    internal bool Describes(FileSystemJunk file) =>
        file.Path is FileInfo && file.Application is { } app && app.FactoryFiles.Contains(this) &&
        RemovalPolicy.CanSuggestByName(app) && string.Equals(file.ReviewedPath, _path, StringComparison.OrdinalIgnoreCase) &&
        Unchanged();

    private bool Unchanged()
    {
        try { return Read(_path, DocumentsRoot) == _before; }
        catch (Exception ex) when (ExternalFailure.Path(ex)) { return false; }
    }

    private static Snapshot? Read(string path, string? documentsRoot = null)
    {
        if (!File.Exists(path) || FileSystemGuard.HasLink(path) || !FileSystemGuard.IsCanonicalPath(path) ||
            !RemovalLocations.Default.Allows(path, directory: false) || RecoveryData.IsProtectedPath(path, documentsRoot) ||
            (path.EndsWith(".db", StringComparison.OrdinalIgnoreCase) && HasSidecar(path)) ||
            FileSystemGuard.ReadIdentity(path, false) is not { Size: > 0 and <= 2097152 } id)
            return null;
        using var stream = File.OpenRead(path);
        return new Snapshot(id, Convert.ToHexString(SHA256.HashData(stream)));
    }

    private static void CaptureEditor(List<FactoryFile> files, string install, string profile)
    {
        if (!SafeRoot(profile) || !SafeRoot(install) || PathTools.PathsEqual(install, profile) ||
            !File.Exists(Path.Combine(install, "notepad++.exe"))) return;

        foreach (var name in new[] { "langs", "stylers" })
        {
            var template = Path.Combine(install, name + ".model.xml");
            var path = Path.Combine(profile, name + ".xml");
            if (Read(template) is not { } model || Read(path) is not { } original ||
                (model.Digest != original.Digest && !KnownSerialization(model.Digest, original.Digest) &&
                 (!DefaultXml.Matches(template, path) || Read(template) != model || Read(path) != original))) continue;
            files.Add(new FactoryFile("Notepad++", path, original));
        }

        // These two built-in XML documents and four examples have no separate local model.
        foreach (var (leaf, digest) in Examples)
            MatchExact(files, "Notepad++", profile, leaf, digest);
    }

    // The vendor's XML serializer can also rewrite comments or empty nodes.
    // Both sides must match an independently captured, clean release pair.
    private static bool KnownSerialization(string template, string profile) => (template, profile) is
        ("FB2A98A1CD701CF5C05723E337666B786ED9D5CB5DBD6C93C11E0D5C80A8A671", "77A383EFFAB99165BE551DD5822B124F42008850A199072A958918F5AEF6559B") or
        ("782C193C8A962D746735F7AA75C25BA3ECAE5662E867CF27E4DF60F906BDEA38", "9827AC54EBF18706BDFDA1713C6AE69CCD791059DF346DED9BE8D6CE3052F60A");

    // Provenance and the update procedure for immutable defaults are in doc/cleanup.md.
    private static readonly (string Name, string Digest)[] Examples =
    [
        ("shortcuts.xml", "4E7BC3A7A30FE8E84C17D23E9741FADFE1071D77BF44D07DF92FEE387D78E93B"),
        ("contextMenu.xml", "CEE7492B0F600D952DA489F4B097896C47217959E1597F2529D5004FE1EB08AA"),
        ("tabContextMenu_example.xml", "6711713A015EEA4A35540A8CAA29BE3D4583C7748D8E33909BB5CAC921396A0E"),
        ("toolbarButtonsConf_example.xml", "E3CFC08C31D7B0A09DAF201330F64C503F0894F6632CDB2627D5A5866CA44FB9"),
        (@"userDefineLangs\markdown._preinstalled.udl.xml", "65E1ADEA4BDBD9B85D06AF5DDA7B1E7FFB5EC9460FE3306867B50BC25D6D3A50"),
        (@"userDefineLangs\markdown._preinstalled_DM.udl.xml", "26AFDC118746C0AF695F24E18F7595EA3065B63C869B102FB40C2919F3B1D936")
    ];

    private static bool SafeRoot(string path) => Directory.Exists(path) && !FileSystemGuard.HasLink(path) &&
        FileSystemGuard.IsCanonicalPath(path) && FolderRemoval.IsCandidate(path);

    private static void MatchExact(List<FactoryFile> files, string product, string root, string leaf, string expected,
        string? documentsRoot = null)
    {
        var path = Path.Combine(root, leaf);
        if (Read(path, documentsRoot) is { } original && original.Digest == expected)
            files.Add(new FactoryFile(product, path, original, documentsRoot));
    }

    private static bool HasSidecar(string path)
    {
        foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
        {
            try
            {
                _ = File.GetAttributes(path + suffix);
                return true;
            }
            catch (FileNotFoundException) { }
        }
        return false;
    }

    private static void CaptureAudio(List<FactoryFile> files, string profile, string? version)
    {
        if (version != "3.7.9" || !SafeRoot(profile)) return;
        MatchExact(files, "Audacity", profile, "pluginsettings.cfg", "727357E84243F81E768FE8BF51D315F33895B9CE4BCD54110AE7646667E5CDD2");
        MatchExact(files, "Audacity", profile, "pluginregistry.cfg", "0013F5CFDB79DF40E3B636D96E718808C087E741DD356363381B7F8D14931E95");
        MatchExact(files, "Audacity", profile, "audiocom_sync.db", "1433A15F8994902A6909E51E492BE554A34B5D919815ADE9E643B0834B31AE3B");
    }

    private static void CaptureShareX(List<FactoryFile> files, string documents, string? version)
    {
        var profile = Path.Combine(documents, "ShareX");
        if (!SafeRoot(profile) || !File.Exists(Path.Combine(profile, "ApplicationConfig.json"))) return;
        if (version == "22.5.0")
        {
            MatchExact(files, "ShareX", profile, "History.db", "9EB992C75D91828550E1CC2891B3A4EF83A23F3FFAC73D753AE9B535C0834945", documents);
            MatchExact(files, "ShareX", profile, "HotkeysConfig.json", "54472B70999D649FA3267581EA2A671652C8E4EBEF91E19F97A708DD5D2A565E", documents);
            MatchExact(files, "ShareX", profile, "UploadersConfig.json", "0D622AF7E3EA95FA716E3AE6E93C6B0650944699A5FF7F079DDEA219D1EB50AD", documents);
        }

        var logs = Path.Combine(profile, "Logs");
        if (!SafeRoot(logs)) return;
        foreach (var path in Directory.EnumerateFiles(logs, "ShareX-Log-????-??.txt").Take(120))
        {
            if (!DateOnly.TryParseExact(Path.GetFileName(path), "'ShareX-Log-'yyyy-MM'.txt'",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _) || Read(path, documents) is not { } original)
                continue;
            using var reader = File.OpenText(path);
            if (!LogEntry(reader.ReadLine(), "ShareX starting.") || !LogEntry(reader.ReadLine(), "Version: ") ||
                !LogEntry(reader.ReadLine(), "Build: ")) continue;
            var valid = true;
            while (reader.ReadLine() is { } line)
            {
                if (LogEntry(line, "")) continue;
                valid = false;
                break;
            }
            if (valid) files.Add(new FactoryFile("ShareX", path, original, documents));
        }

        static bool LogEntry(string? line, string prefix) => line is { Length: > 26 } &&
            DateTime.TryParseExact(line.AsSpan(0, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _) && line.AsSpan(23).StartsWith(" - " + prefix, StringComparison.Ordinal);
    }
}
