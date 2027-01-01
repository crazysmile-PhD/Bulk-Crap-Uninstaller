#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Lists;

public sealed class FilterCondition : ITestEntry, ICloneable
{
    private ApplicationProperty? _target;
    private string[]? _words;
    private Regex? _pattern;
    private bool _invalidPattern;
    private bool _timedOut;

    // Repainting the current result must not retry a pathological input.
    // Only a new query can clear a timeout. Syntax errors belong to the text.
    internal void BeginSearch() => _timedOut = false;

    public FilterCondition() : this(string.Empty) { }

    public FilterCondition(string? filterText) : this(filterText, ComparisonMethod.Any, null) { }

    public FilterCondition(string? filterText, ComparisonMethod comparisonMethod, string? targetPropertyName)
    {
        TargetPropertyId = targetPropertyName;
        FilterText = filterText ?? Localisation.UninstallListEditor_NewCondition;
        ComparisonMethod = comparisonMethod;
    }

    public bool Enabled { get; set; } = true;
    public bool InvertResults { get; set; }
    public ComparisonMethod ComparisonMethod
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            BeginSearch();
        }
    }

    [AllowNull]
    public string FilterText
    {
        get;
        set
        {
            if (field == value) return;
            field = value ?? string.Empty;
            _words = null;
            _pattern = null;
            _invalidPattern = false;
            BeginSearch();
        }
    } = string.Empty;

    [AllowNull]
    public string TargetPropertyId
    {
        get => _target?.Id ?? string.Empty;
        set
        {
            if (TargetPropertyId == (value ?? string.Empty)) return;
            if (string.IsNullOrEmpty(value))
                _target = null;
            else if (ApplicationProperty.FilterTargets.TryGetValue(value, out var property))
                _target = property;
            else
                throw new ArgumentException($"Unknown uninstall list field '{value}'.", nameof(value));
            BeginSearch();
        }
    }

    public object Clone() => new FilterCondition(FilterText, ComparisonMethod, TargetPropertyId)
    {
        Enabled = Enabled,
        InvertResults = InvertResults
    };

    internal bool IsValid
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FilterText) || !Enum.IsDefined(ComparisonMethod)) return false;
            if (ComparisonMethod == ComparisonMethod.Regex) return GetPattern() != null;
            if (ComparisonMethod != ComparisonMethod.Equals || _target?.PossibleStrings is not { } valid) return true;
            foreach (var choice in valid)
                if (FilterText.Equals(choice, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    private Regex? GetPattern()
    {
        if (_invalidPattern || _timedOut) return null;
        try
        {
            return _pattern ??= new Regex(FilterText, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (RegexParseException)
        {
            _invalidPattern = true;
            return null;
        }
    }

    public bool? TestEntry(ApplicationUninstallerEntry input)
    {
        if (!Enabled || input == null || !IsValid) return null;
        try
        {
            if (_target != null)
            {
                var text = _target.ReadText(input);
                return string.IsNullOrEmpty(text) ? null : Matches(text) != InvertResults;
            }

            var hasValue = false;
            foreach (var property in ApplicationProperty.Searchable)
            {
                var text = property.ReadText(input);
                if (string.IsNullOrEmpty(text)) continue;
                hasValue = true;
                if (Matches(text)) return !InvertResults;
            }
            return hasValue ? InvertResults : null;
        }
        catch (RegexMatchTimeoutException)
        {
            _timedOut = true;
            return null;
        }
    }

    // Match and deduplicate using the same rule. Only the executable path is case-insensitive.
    internal bool EqualValue(string text)
    {
        if (text == FilterText) return true;
        if (TargetPropertyId is not (nameof(ApplicationUninstallerEntry.UninstallString) or
            nameof(ApplicationUninstallerEntry.QuietUninstallString)))
            return text.Equals(FilterText, StringComparison.OrdinalIgnoreCase);

        return ProcessStartCommand.TryParse(FilterText, out var rule) &&
            ProcessStartCommand.TryParse(text, out var candidate) && rule.Arguments == candidate.Arguments &&
            Uninstaller.UninstallManager.SameExecutable(rule.FileName, candidate.FileName);
    }

    private bool Matches(string text)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        switch (ComparisonMethod)
        {
            case ComparisonMethod.Equals: return EqualValue(text);
            case ComparisonMethod.StartsWith: return text.StartsWith(FilterText, comparison);
            case ComparisonMethod.EndsWith: return text.EndsWith(FilterText, comparison);
            case ComparisonMethod.Contains: return text.Contains(FilterText, comparison);
            case ComparisonMethod.Regex: return GetPattern()?.IsMatch(text) == true;
            case ComparisonMethod.Any:
                _words ??= FilterText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                foreach (var word in _words)
                    if (text.Contains(word, comparison)) return true;
                return false;
            default: throw new InvalidOperationException("Unknown comparison method.");
        }
    }

    public override string ToString() => FilterText;
}
