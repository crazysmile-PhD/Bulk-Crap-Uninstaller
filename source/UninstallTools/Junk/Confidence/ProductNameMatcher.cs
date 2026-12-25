#nullable enable
using System;
using Klocman.Tools;

namespace UninstallTools.Junk.Confidence;

// Scoped to one target. Trimming versions and publisher suffixes is expensive in directory loops.
internal readonly struct ProductNameMatcher
{
    private readonly string _product;
    private readonly string? _withoutPublisher;

    internal ProductNameMatcher(ApplicationUninstallerEntry app)
    {
        _product = app.DisplayNameTrimmed.ToUpperInvariant();
        var publisher = app.PublisherTrimmed.ToUpperInvariant();
        _withoutPublisher = publisher.Length > 4 && _product.Contains(publisher, StringComparison.Ordinal)
            ? _product.Replace(publisher, "", StringComparison.Ordinal).Trim()
            : null;
    }

    // A truncated registry name also needs the publisher branch. Do not
    // apply the general search's edit distance or arbitrary substring match.
    internal bool MatchesPrefix(string name)
    {
        if (name.Length <= 4) return false;
        name = name.Replace('_', ' ');
        return _product.StartsWith(name, StringComparison.OrdinalIgnoreCase) ||
               _withoutPublisher?.StartsWith(name, StringComparison.OrdinalIgnoreCase) == true;
    }

    internal int Match(string name)
    {
        name = name.Replace('_', ' ').ToUpperInvariant().Trim();
        var shortest = Math.Min(_product.Length, name.Length);
        if (shortest <= 4) return -1;

        var distance = Sift4.SimplestDistance(_product, name, 1);
        if (distance <= 1) return distance;

        if (_withoutPublisher != null)
        {
            if (_withoutPublisher.Length <= 4) return -1;
            var trimmedDistance = Sift4.SimplestDistance(_withoutPublisher, name, 1);
            if (trimmedDistance <= 1) return trimmedDistance;
        }

        if (name.Contains(_product, StringComparison.Ordinal) || _product.Contains(name, StringComparison.Ordinal)) return 2;
        return distance < shortest / 3 ? distance : -1;
    }
}
