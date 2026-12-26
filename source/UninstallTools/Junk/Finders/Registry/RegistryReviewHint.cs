#nullable enable
using System;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

// A product settings subtree or a file association for manual review. A score
// explains its relevance but does not authorize an unattended tree removal.
internal sealed class RegistryReviewHint : IJunkSource
{
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private readonly RegistryKeyJunk _item;
    internal bool Association { get; }

    private RegistryReviewHint(string path, ApplicationUninstallerEntry target, bool association)
    {
        _item = new RegistryKeyJunk(path, target, this);
        Association = association;
    }

    public string CategoryName => Localisation.Junk_Registry_GroupName;

    internal static bool SafeProduct(string name) => name.Length >= 4 && OwnedRegistry.Safe(name) &&
        !name.Equals("Applications", IgnoreCase) && !name.Equals("AppX", IgnoreCase);

    internal static bool IsAssociation(string product, string name)
    {
        if (!SafeProduct(product) || !OwnedRegistry.Safe(name) || !name.StartsWith(product, IgnoreCase) ||
            !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+')) return false;
        var suffix = name.AsSpan(product.Length);
        // Examples of file type identifiers: Product.ZIP and ProductPDF.
        return suffix.IsEmpty || suffix[0] == '.' ||
            suffix.Length is >= 2 and <= 12 && !suffix.ContainsAnyExceptInRange('A', 'Z');
    }

    internal static RegistryKeyJunk? Create(string branch, string name, ApplicationUninstallerEntry target,
        bool association, bool publisher)
    {
        if (!SafeProduct(name) || !association && branch.EndsWith(@"\Classes", IgnoreCase)) return null;
        var hint = new RegistryReviewHint(branch + "\\" + name, target, association);
        if (!hint.Matches(hint._item)) return null;
        hint._item.Confidence.Add(ConfidenceRecords.ProductNamePerfectMatch with { Ambiguous = true });
        if (publisher) hint._item.Confidence.Add(ConfidenceRecords.CompanyNameMatch);
        return hint._item;
    }

    internal bool Matches(RegistryKeyJunk item)
    {
        if (!ReferenceEquals(_item, item) || item.Application is not { } app ||
            !RemovalPolicy.CanSuggestByName(app)) return false;
        try
        {
            using var key = item.OpenRegKey();
            if (key == null) return false;
            var directory = app.CapturedRegistryRoot ?? app.ConfirmedInstallLocation;
            var hasCommand = false;
            RegistryTree.Visit(key, node =>
            {
                if (!OwnedRegistry.NoLinks(node.Name)) throw new InvalidDataException();
                if (!Association)
                {
                    if (SoftwareRegKeyScanner.HasLocationField(node)) throw new InvalidDataException();
                    return;
                }
                if (node == key && node.GetValue("URL Protocol") != null ||
                    node.GetValue("DelegateExecute") != null) throw new InvalidDataException();
                var command = node.Name.EndsWith(@"\command", IgnoreCase);
                if (!command && !node.Name.EndsWith(@"\DefaultIcon", IgnoreCase)) return;
                if (directory == null || !FolderRemoval.IsCandidate(directory) ||
                    !ProcessStartCommand.TryParse(node.GetValue("") as string, out var program) ||
                    !WindowsCommands.IsDrivePath(program.FileName) ||
                    !PathTools.IsFilesystemPathInsideBasePath(directory, program.FileName, false) ||
                    command && !program.FileName.EndsWith(".exe", IgnoreCase) ||
                    !OwnedRegistry.Missing(program.FileName)) throw new InvalidDataException();
                hasCommand |= command;
            });
            // An incomplete ProgID can be recognized from its product + suffix
            // even after the publisher has removed its command and icon.
            if (!Association) return key.SubKeyCount > 0;
            if (item.RegKeyParentPath is not (SoftwareRegKeyScanner.KeyCu + @"\Classes" or
                SoftwareRegKeyScanner.KeyLm + @"\Classes")) return false;
            var products = TargetedReferences.ProductNames(app, null);
            if (RegistryNameHints.ExecutableName(app) is { } stem) products.Add(stem);
            return products.Any(product => (hasCommand || product.Length < item.RegKeyName.Length) &&
                IsAssociation(product, item.RegKeyName));
        }
        catch (Exception error) when (ExternalFailure.Path(error) || error is InvalidDataException) { return false; }
    }
}
