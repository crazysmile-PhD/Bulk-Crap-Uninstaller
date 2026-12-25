using System;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Resources;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Lists;
using UninstallTools.Uninstaller;
using Labels = UninstallTools.Properties.Localisation;
using Common = Klocman.Properties.Localisation;

namespace BulkCrapUninstaller;

internal sealed class Choice<T>(T value, Func<T, string> label)
{
    internal T Value { get; } = value;
    public override string ToString() => label(Value);
}

// Use the active UI culture on every read, even for previously created combo box items.
internal static class DisplayLabels
{
    internal static string GetLocalisedName(this MachineType value) => value switch
    {
        MachineType.Unknown => CommonStrings.Unknown,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this YesNoAsk value) => value switch
    {
        YesNoAsk.Ask => Common.Enums_YesNoAsk_Ask,
        YesNoAsk.Yes => Common.Yes,
        YesNoAsk.No => Common.No,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this UninstallerType value) => value switch
    {
        UninstallerType.Unknown => Labels.UninstallerType_Unknown,
        UninstallerType.Msiexec => Labels.UninstallerType_Msiexec,
        UninstallerType.InnoSetup => Labels.UninstallerType_InnoSetup,
        UninstallerType.Steam => Labels.UninstallerType_Steam,
        UninstallerType.Nsis => Labels.UninstallerType_NSIS,
        UninstallerType.InstallShield => Labels.UninstallerType_InstallShield,
        UninstallerType.SdbInst => Labels.UninstallerType_SdbInst,
        UninstallerType.WindowsFeature => Labels.UninstallerType_WindowsFeature,
        UninstallerType.StoreApp => Labels.UninstallerType_StoreApp,
        UninstallerType.SimpleDelete => Labels.UninstallerType_SimpleDelete,
        UninstallerType.Chocolatey => Labels.UninstallerType_Chocolatey,
        UninstallerType.Oculus => Labels.UninstallerType_Oculus,
        UninstallerType.PowerShell => Labels.UninstallerType_PowerShell,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this UninstallStatus value) => value switch
    {
        UninstallStatus.Uninstalling => Labels.UninstallStatus_Uninstalling,
        UninstallStatus.Waiting => Labels.UninstallStatus_Waiting,
        UninstallStatus.Completed => Labels.UninstallStatus_Completed,
        UninstallStatus.Failed => Labels.UninstallStatus_Failed,
        UninstallStatus.Skipped => Labels.UninstallStatus_Skipped,
        UninstallStatus.Protected => Labels.UninstallStatus_Protected,
        UninstallStatus.Invalid => Labels.UninstallStatus_Invalid,
        UninstallStatus.Paused => Labels.UninstallStatus_Paused,
        UninstallStatus.Unconfirmed => Labels.UninstallStatus_Unconfirmed,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this ConfidenceLevel value) => value switch
    {
        ConfidenceLevel.Unknown => Labels.Confidence_Unknown,
        ConfidenceLevel.Bad => Labels.Confidence_Bad,
        ConfidenceLevel.Questionable => Labels.Confidence_Questionable,
        ConfidenceLevel.Good => Labels.Confidence_Good,
        ConfidenceLevel.VeryGood => Labels.Confidence_VeryGood,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this ComparisonMethod value) => value switch
    {
        ComparisonMethod.Equals => Labels.FilterComparisonMethod_Equals,
        ComparisonMethod.Any => Labels.FilterComparisonMethod_Any,
        ComparisonMethod.Contains => Labels.FilterComparisonMethod_Contains,
        ComparisonMethod.StartsWith => Labels.FilterComparisonMethod_StartsWith,
        ComparisonMethod.EndsWith => Labels.FilterComparisonMethod_EndsWith,
        ComparisonMethod.Regex => Labels.FilterComparisonMethod_Regex,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this UninstallerListDoubleClickAction value) => value switch
    {
        UninstallerListDoubleClickAction.DoNothing => Localisable.UninstallerListDoubleClickAction_DoNothing,
        UninstallerListDoubleClickAction.OpenProperties => Localisable.UninstallerListDoubleClickAction_Properties,
        UninstallerListDoubleClickAction.Uninstall => Localisable.UninstallerListDoubleClickAction_Uninstall,
        _ => value.ToString()
    };

    internal static string GetLocalisedName(this Enum value) => value switch
    {
        MachineType item => item.GetLocalisedName(),
        YesNoAsk item => item.GetLocalisedName(),
        UninstallerType item => item.GetLocalisedName(),
        UninstallStatus item => item.GetLocalisedName(),
        ConfidenceLevel item => item.GetLocalisedName(),
        ComparisonMethod item => item.GetLocalisedName(),
        UninstallerListDoubleClickAction item => item.GetLocalisedName(),
        _ => value.ToString()
    };
}
