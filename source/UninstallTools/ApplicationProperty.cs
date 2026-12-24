#nullable enable
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Klocman.Tools;
using Entry = UninstallTools.ApplicationUninstallerEntry;
using Labels = UninstallTools.Properties.Localisation;

namespace UninstallTools;

// One explicit set of public values for properties, copy templates and filters.
// Adding an implementation detail to an entry must not expose it in these surfaces.
internal sealed class ApplicationProperty(string id, Func<string> label, Func<Entry, object?> read,
    string[]? choices = null, bool filterable = true, bool overview = true)
{
    private static readonly string[] BooleanChoices = [bool.TrueString, bool.FalseString];
    private static readonly string[] UninstallerChoices = Enum.GetNames<UninstallerType>().Order(StringComparer.Ordinal).ToArray();
    private static readonly string[] ArchitectureChoices = Enum.GetNames<MachineType>().Order(StringComparer.Ordinal).ToArray();

    internal string Id { get; } = id;
    internal string DisplayName => label();
    internal object? Read(Entry entry) => read(entry);
    internal string? ReadText(Entry entry) => read(entry)?.ToString();
    internal string[]? PossibleStrings { get; } = choices;
    internal bool InOverview { get; } = overview;
    private bool Filterable { get; } = filterable;
    public override string ToString() => DisplayName;

    internal static IReadOnlyList<ApplicationProperty> All { get; } =
    [
        new(nameof(Entry.DisplayName), static () => Labels.DisplayName, static entry => entry.DisplayName),
        new(nameof(Entry.Publisher), static () => Labels.Publisher, static entry => entry.Publisher),
        new(nameof(Entry.DisplayVersion), static () => Labels.DisplayVersion, static entry => entry.DisplayVersion),
        new(nameof(Entry.InstallDate), static () => Labels.InstallDate, static entry => entry.InstallDate, filterable: false),
        new(nameof(Entry.EstimatedSize), static () => Labels.EstimatedSize, static entry => entry.EstimatedSize, filterable: false),
        new(nameof(Entry.InstallLocation), static () => Labels.InstallLocation, static entry => entry.InstallLocation),
        new(nameof(Entry.Is64Bit), static () => Labels.Is64Bit, static entry => entry.Is64Bit, ArchitectureChoices),
        new(nameof(Entry.UninstallerKind), static () => Labels.UninstallerKind, static entry => entry.UninstallerKind, UninstallerChoices),
        new(nameof(Entry.AboutUrl), static () => Labels.AboutUrl, static entry => entry.AboutUrl),
        new(nameof(Entry.Comment), static () => Labels.Comment, static entry => entry.Comment, filterable: false),
        new(nameof(Entry.CustomNote), static () => Labels.CustomNote, static entry => entry.CustomNote, filterable: false),
        new(nameof(Entry.IsRegistered), static () => Labels.IsRegistered, static entry => entry.IsRegistered, filterable: false),
        new(nameof(Entry.HasStartups), static () => Labels.HasStartupEntries, static entry => entry.HasStartups, BooleanChoices),
        new(nameof(Entry.UninstallPossible), static () => Labels.UninstallPossible, static entry => entry.UninstallPossible, filterable: false),
        new(nameof(Entry.QuietUninstallPossible), static () => Labels.QuietUninstallPossible, static entry => entry.QuietUninstallPossible, filterable: false),
        new(nameof(Entry.UninstallString), static () => Labels.UninstallString, static entry => entry.UninstallString),
        new(nameof(Entry.QuietUninstallString), static () => Labels.QuietUninstallString, static entry => entry.QuietUninstallString),
        new(nameof(Entry.BundleProviderKey), static () => Labels.BundleProviderKey, static entry => entry.BundleProviderKey),
        new(nameof(Entry.DisplayIcon), static () => Labels.DisplayIcon, static entry => entry.DisplayIcon, filterable: false),
        new(nameof(Entry.InstallSource), static () => Labels.InstallSource, static entry => entry.InstallSource),
        new(nameof(Entry.IsProtected), static () => Labels.IsProtected, static entry => entry.IsProtected, BooleanChoices),
        new(nameof(Entry.IsOrphaned), static () => Labels.IsOrphaned, static entry => entry.IsOrphaned, BooleanChoices),
        new(nameof(Entry.IsUpdate), static () => Labels.IsUpdate, static entry => entry.IsUpdate, BooleanChoices),
        new(nameof(Entry.IsValid), static () => Labels.IsValid, static entry => entry.IsValid, BooleanChoices),
        new(nameof(Entry.IsWebBrowser), static () => Labels.IsWebBrowser, static entry => entry.IsWebBrowser, BooleanChoices),
        new(nameof(Entry.ModifyPath), static () => Labels.ModifyPath, static entry => entry.ModifyPath),
        new(nameof(Entry.ParentKeyName), static () => Labels.ParentKeyName, static entry => entry.ParentKeyName, filterable: false),
        new(nameof(Entry.RegistryKeyName), static () => Labels.RegistryKeyName, static entry => entry.RegistryKeyName),
        new(nameof(Entry.RegistryPath), static () => Labels.RegistryPath, static entry => entry.RegistryPath),
        new(nameof(Entry.SystemComponent), static () => Labels.SystemComponent, static entry => entry.SystemComponent, BooleanChoices),
        new(nameof(Entry.UninstallerFullFilename), static () => Labels.UninstallerFullFilename, static entry => entry.UninstallerFullFilename),
        new(nameof(Entry.UninstallerLocation), static () => Labels.UninstallerLocation, static entry => entry.UninstallerLocation, filterable: false),
        new(nameof(Entry.DisplayNameTrimmed), static () => Labels.DisplayNameTrimmed, static entry => entry.DisplayNameTrimmed, filterable: false, overview: false),
        new(nameof(Entry.PublisherTrimmed), static () => Labels.PublisherTrimmed, static entry => entry.PublisherTrimmed, filterable: false, overview: false),
        new(nameof(Entry.RatingId), static () => nameof(Entry.RatingId), static entry => entry.RatingId, filterable: false, overview: false),
        new(nameof(Entry.StartupEntries), static () => Labels.StartupEntries, static entry => entry.StartupEntries, filterable: false, overview: false),
    ];

    internal static FrozenDictionary<string, ApplicationProperty> FilterTargets { get; } =
        All.Where(p => p.Filterable).ToFrozenDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    internal static ReadOnlySpan<ApplicationProperty> Searchable => TextTargets;
    private static readonly ApplicationProperty[] TextTargets =
        All.Where(p => p.Filterable && p.PossibleStrings == null).ToArray();

    internal static string AllPropertiesLabel => Labels.ComparisonTargetInfo_AllProperties;
}
