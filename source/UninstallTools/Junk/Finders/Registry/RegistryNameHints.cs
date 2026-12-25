#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

// Optional post-uninstall review. Probe exact product keys and list only the
// immediate children of known publisher keys. Never enumerate a software hive.
internal sealed class RegistryNameHints(IReadOnlyCollection<ApplicationUninstallerEntry> batch,
    params string[] roots) : IJunkCreator
{
    private readonly Dictionary<string, string[]> _children = new(StringComparer.OrdinalIgnoreCase);
    private (ApplicationUninstallerEntry App, string Product, string Publisher)[] _owners = [];

    public string CategoryName => Localisation.Junk_Registry_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
    {
        _children.Clear();
        // Removed siblings are absent from the refreshed inventory, but they
        // can still make a shared abbreviation ambiguous within the batch.
        _owners = allUninstallers.Concat(batch).Distinct()
            .Select(app => (app, Normalize(app.DisplayName), Normalize(app.PublisherTrimmed))).ToArray();
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if (target.IsProtected || target.Package != null ||
            target.UninstallerKind is UninstallerType.WindowsFeature or UninstallerType.StoreApp or UninstallerType.Steam or UninstallerType.Oculus ||
            !RemovalPolicy.RegistrationRemoved(target)) yield break;

        var products = TargetedReferences.ProductNames(target, null);
        if (products.Count == 0) yield break;
        var publishers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TargetedReferences.SafeName(target.Publisher)) publishers.Add(target.Publisher);
        var trimmed = target.PublisherTrimmed;
        if (TargetedReferences.SafeName(trimmed)) publishers.Add(trimmed);
        var matcher = new ProductNameMatcher(target);

        foreach (var root in roots)
        {
            foreach (var product in products)
                if (Candidate(root, product) is { } exact) yield return exact;

            foreach (var publisher in publishers)
            {
                var branch = root + "\\" + publisher;
                if (!_children.TryGetValue(branch, out var names))
                {
                    using var company = RegistryTools.OpenRegistryKey(branch);
                    names = company?.GetSubKeyNames() ?? [];
                    _children.Add(branch, names);
                }
                foreach (var name in names)
                    if ((products.Contains(name) || matcher.MatchesPrefix(name)) &&
                        Candidate(branch, name) is { } match) yield return match;
            }
        }

        RegistryKeyJunk? Candidate(string branch, string name)
        {
            if (!TargetedReferences.SafeName(name) || name.Length < 2) return null;
            var path = branch + "\\" + name;
            using var key = RegistryTools.OpenRegistryKey(path);
            if (!IsPathlessLeaf(key)) return null;
            var normalized = Normalize(name);
            if (_owners.Any(other => other.Publisher.Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
                other.App != target && other.Product.Contains(normalized, StringComparison.OrdinalIgnoreCase))) return null;

            var hint = new RegistryKeyJunk(path, target, this);
            // A match is a reason to show the key, never to preselect it.
            hint.Confidence.Add(new ConfidenceRecord(0) { Ambiguous = true });
            return hint;
        }
    }

    private static string Normalize(string name) => name.Replace('_', ' ').Trim();

    internal static bool IsPathlessLeaf(RegistryKey? key) =>
        key is { SubKeyCount: 0 } && !SoftwareRegKeyScanner.HasLocationField(key);
}
