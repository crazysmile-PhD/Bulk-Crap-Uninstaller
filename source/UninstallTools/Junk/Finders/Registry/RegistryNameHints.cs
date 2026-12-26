#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Registry;

internal sealed class RegistryNameHints(IReadOnlyCollection<ApplicationUninstallerEntry> batch,
    params string[] roots) : IJunkCreator
{
    private readonly Dictionary<string, string[]> _children = new(StringComparer.OrdinalIgnoreCase);
    private (ApplicationUninstallerEntry App, string Product, string Publisher)[] _owners = [];
    internal bool IncludeRelatedKeys { get; init; }

    public string CategoryName => Localisation.Junk_Registry_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
    {
        _children.Clear();
        _owners = allUninstallers.Concat(batch).Distinct()
            .Select(app => (app, Normalize(app.DisplayName), Normalize(app.PublisherTrimmed))).ToArray();
    }

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if (!RemovalPolicy.CanSuggestByName(target)) yield break;

        var products = TargetedReferences.ProductNames(target, null);
        if (IncludeRelatedKeys && ExecutableName(target) is { } stem) products.Add(stem);
        if (IncludeRelatedKeys && TargetedReferences.ShortProductName(target) is { } abbreviation)
            products.Add(abbreviation);
        if (products.Count == 0) yield break;
        var publishers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TargetedReferences.SafeName(target.Publisher)) publishers.Add(target.Publisher);
        var trimmed = target.PublisherTrimmed;
        if (TargetedReferences.SafeName(trimmed)) publishers.Add(trimmed);
        var compact = trimmed.Replace(" ", "", StringComparison.Ordinal);
        if (IncludeRelatedKeys && TargetedReferences.SafeName(compact)) publishers.Add(compact);
        var matcher = new ProductNameMatcher(target);

        foreach (var root in roots)
        {
            foreach (var product in products)
                if (Candidate(root, product, false) is { } exact) yield return exact;

            foreach (var publisher in publishers)
            {
                var branch = root + "\\" + publisher;
                foreach (var name in Children(branch))
                    if ((ProductMatch(name, true) || matcher.MatchesPrefix(name)) &&
                        Candidate(branch, name, true) is { } match) yield return match;
            }

            // Sort the Classes names once per hive. Do not open every class on each uninstall.
            if (!IncludeRelatedKeys || root is not (SoftwareRegKeyScanner.KeyCu or SoftwareRegKeyScanner.KeyLm)) continue;
            var classes = root + @"\Classes";
            var names = Children(classes);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var product in products)
            {
                if (!RegistryReviewHint.SafeProduct(product)) continue;
                var start = Array.BinarySearch(names, product, StringComparer.OrdinalIgnoreCase);
                for (var i = start < 0 ? ~start : start; i < names.Length; i++)
                {
                    var name = names[i];
                    if (!name.StartsWith(product, StringComparison.OrdinalIgnoreCase)) break;
                    if (!RegistryReviewHint.IsAssociation(product, name) || !seen.Add(name) ||
                        OtherOwner(name) || OtherOwner(product)) continue;
                    if (RegistryReviewHint.Create(classes, name, target, association: true, publisher: false) is { } hint)
                        yield return hint;
                }
            }
        }

        bool OtherOwner(string name)
        {
            var normalized = Normalize(name);
            return _owners.Any(other => other.App != target &&
                (other.Publisher.Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
                 other.Product.Contains(normalized, StringComparison.OrdinalIgnoreCase)));
        }

        bool ProductMatch(string name, bool publisher) => products.Contains(name) ||
            IncludeRelatedKeys && publisher && products.Any(product =>
                RegistryReviewHint.SafeProduct(product) && name.Length > product.Length &&
                name[product.Length] is '-' or '.' or '_' && name.StartsWith(product, StringComparison.OrdinalIgnoreCase));

        RegistryKeyJunk? Candidate(string branch, string name, bool publisher)
        {
            if (!TargetedReferences.SafeName(name) || name.Length < 2) return null;
            var path = branch + "\\" + name;
            using var key = RegistryTools.OpenRegistryKey(path);
            if (key == null || OtherOwner(name)) return null;
            if (!IsPathlessLeaf(key))
                return IncludeRelatedKeys && ProductMatch(name, publisher) && key.SubKeyCount > 0 &&
                       RegistryReviewHint.SafeProduct(name)
                    ? RegistryReviewHint.Create(branch, name, target, association: false, publisher)
                    : null;
            if (target.PublisherTrimmed.Equals(Normalize(name), StringComparison.OrdinalIgnoreCase)) return null;

            var hint = new RegistryKeyJunk(path, target, this);
            hint.Confidence.Add(new ConfidenceRecord(0) { Ambiguous = true });
            return hint;
        }
    }

    private string[] Children(string branch)
    {
        if (_children.TryGetValue(branch, out var names)) return names;
        using var key = RegistryTools.OpenRegistryKey(branch);
        names = key?.GetSubKeyNames() ?? [];
        Array.Sort(names, StringComparer.OrdinalIgnoreCase);
        _children.Add(branch, names);
        return names;
    }

    internal static string? ExecutableName(ApplicationUninstallerEntry app) =>
        (app.CapturedRegistryExecutable ?? app.DisplayIcon) is { } exe &&
        exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        Path.GetFileNameWithoutExtension(exe) is { Length: >= 4 } stem && TargetedReferences.SafeName(stem) &&
        app.DisplayName.StartsWith(stem, StringComparison.OrdinalIgnoreCase) ? stem : null;

    private static string Normalize(string name) => name.Replace('_', ' ').Trim();

    internal static bool IsPathlessLeaf(RegistryKey? key) =>
        key is { SubKeyCount: 0 } && !SoftwareRegKeyScanner.HasLocationField(key);
}
