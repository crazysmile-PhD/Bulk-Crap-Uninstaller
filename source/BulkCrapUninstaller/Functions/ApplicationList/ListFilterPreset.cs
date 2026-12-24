using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Functions.ApplicationList;

internal sealed class ListFilterPreset
{
    internal static readonly ListFilterPreset Basic = new() { HideMicrosoft = true };
    internal static readonly ListFilterPreset Advanced = new() { HideMicrosoft = true, Orphans = true, Tweaks = true };
    internal static readonly ListFilterPreset SystemComponents = new() { SystemItems = true, Tweaks = true };
    internal static readonly ListFilterPreset Everything = new()
    {
        Orphans = true, SystemItems = true, Protected = true, Updates = true, Tweaks = true
    };

    private bool HideMicrosoft { get; init; }
    private bool Orphans { get; init; }
    private bool SystemItems { get; init; }
    private bool Protected { get; init; }
    private bool Updates { get; init; }
    private bool Tweaks { get; init; }

    private ListFilterPreset() { }

    internal void ApplyTo(Settings settings)
    {
        // Each assignment can notify bound controls. Preserve the original order.
        settings.AdvancedDisplayOrphans = Orphans;
        settings.FilterHideMicrosoft = HideMicrosoft;
        settings.FilterShowSystemComponents = SystemItems;
        settings.FilterShowProtected = Protected;
        settings.FilterShowUpdates = Updates;
        settings.FilterShowWinFeatures = SystemItems;
        settings.FilterShowStoreApps = true;
        settings.FilterShowTweaks = Tweaks;
    }
}
