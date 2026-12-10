using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;

namespace BCU.Wpf.Services;

public static class AppLocalization
{
    private static string _language = "zh-CN";
    private static readonly IReadOnlyDictionary<string, (string Zh, string En)> Strings =
        new Dictionary<string, (string, string)>
        {
            ["SettingsTitle"] = ("设置", "Settings"),
            ["SettingsLanguage"] = ("界面语言", "Interface language"),
            ["SettingsQuiet"] = ("默认优先静默卸载", "Prefer quiet uninstall by default"),
            ["SettingsQuietHint"] = ("使用应用提供的静默卸载程序；不支持时使用普通卸载。", "Use a quiet uninstaller when available; otherwise use the normal uninstaller."),
            ["SettingsScope"] = ("语言设置覆盖已翻译的界面；部分工具窗口和底层消息可能仍使用其他语言。", "Language applies to translated interface text; some tool windows and underlying messages may remain in another language."),
            ["SettingsSave"] = ("保存", "Save"),
            ["SettingsCancel"] = ("取消", "Cancel"),
            ["SettingsSaveFailed"] = ("无法保存设置", "Could not save settings"),
            ["MainTitle"] = ("BCUninstaller · 应用管理", "BCUninstaller · Applications"),
            ["MainSubtitle"] = ("应用管理工作台", "Application management"),
            ["MainInstalledNav"] = ("  已安装的应用", "  Installed applications"),
            ["MainManage"] = ("管理", "Manage"),
            ["MainManageHint"] = ("搜索、筛选并选择应用，以查看详情或批量卸载。", "Search, filter and select applications to inspect or uninstall."),
            ["MainSafety"] = ("安全提示", "Safety"),
            ["MainSafetyHint"] = ("卸载前请确认应用名称。受保护和不支持的项目会被跳过。", "Check application names before uninstalling. Protected and unsupported items are skipped."),
            ["MainRefresh"] = ("↻  刷新列表", "↻  Refresh"),
            ["MainTools"] = ("工具", "Tools"),
            ["MainSettings"] = ("设置…", "Settings…"),
            ["MainCleanup"] = ("扫描所选应用残留", "Scan selected applications for leftovers"),
            ["MainOrphans"] = ("扫描孤儿文件夹", "Scan orphan folders"),
            ["MainStartup"] = ("启动项管理", "Startup items"),
            ["MainMaintenance"] = ("所选应用维护 / 注册表", "Application maintenance / registry"),
            ["MainList"] = ("列表", "List"),
            ["MainSelect"] = ("选择", "Select"),
            ["MainSelectAll"] = ("全选当前列表", "Select all visible"),
            ["MainSelectNone"] = ("取消选择", "Clear selection"),
            ["MainInvertSelection"] = ("反选当前列表", "Invert visible selection"),
            ["MainAdvancedFilter"] = ("高级筛选…", "Advanced filter…"),
            ["MainClearFilter"] = ("清除高级筛选", "Clear advanced filter"),
            ["MainImport"] = ("导入卸载列表…", "Import uninstall list…"),
            ["MainExportList"] = ("导出所选卸载列表…", "Export selected uninstall list…"),
            ["MainExportReport"] = ("导出应用报告…", "Export application report…"),
            ["MainExportBatch"] = ("导出批次卸载脚本…", "Export batch uninstall script…"),
            ["MainExportStore"] = ("导出商店应用脚本…", "Export Store app script…"),
            ["MainTreemap"] = ("磁盘占用图", "Disk usage map"),
            ["MainInstalled"] = ("已安装的应用", "Installed applications"),
            ["MainDescription"] = ("查看、整理和卸载电脑上的软件", "Review, organize and uninstall software"),
            ["MainUninstall"] = ("卸载所选", "Uninstall selected"),
            ["MainForceUninstall"] = ("强制卸载…", "Force uninstall…"),
            ["MainStop"] = ("当前项完成后停止", "Stop after current item"),
            ["MainQuiet"] = ("优先静默", "Prefer quiet"),
            ["MainQuietHint"] = ("优先使用软件提供的静默卸载；不支持时显示正常卸载程序。", "Use a quiet uninstaller if available; otherwise use the normal uninstaller."),
            ["MainAll"] = ("全部应用", "All applications"),
            ["MainUninstallable"] = ("可卸载", "Uninstallable"),
            ["MainProtected"] = ("受保护", "Protected"),
            ["MainExample"] = ("示例应用", "Example"),
            ["MainSearch"] = ("搜索", "Search"),
            ["MainSearchHint"] = ("按名称或发行商搜索", "Search by name or publisher"),
            ["MainApplicationList"] = ("应用列表", "Applications"),
            ["MainApplication"] = ("应用", "Application"),
            ["MainPublisher"] = ("发行商", "Publisher"),
            ["MainVersion"] = ("版本", "Version"),
            ["MainType"] = ("类型", "Type"),
            ["MainDetails"] = ("应用详情", "Application details"),
            ["MainDetailsHint"] = ("选择列表中的应用以查看信息", "Select an application to view details"),
            ["MainNoSelection"] = ("尚未选择应用", "No application selected"),
            ["MainSelectionHint"] = ("支持按住 Ctrl 选择多个项目", "Hold Ctrl to select multiple items"),
            ["MainSizeDate"] = ("大小 / 安装日期", "Size / install date"),
            ["MainLocation"] = ("安装位置", "Install location"),
            ["MainStatus"] = ("状态", "Status"),
            ["CleanupTitle"] = ("审查应用残留", "Review application leftovers"),
            ["OrphanTitle"] = ("审查孤儿文件夹", "Review orphan folders"),
            ["CleanupIntro"] = ("扫描结果是推测，应用可能仍在使用这些项目。请逐项核对；所有项目默认不勾选。", "Results are estimates; applications may still use these items. Review each item; none are selected by default."),
            ["OrphanIntro"] = ("扫描结果是推测，并不保证文件夹已无用途。请逐项核对；所有项目默认不勾选。", "Results are estimates and folders may still be needed. Review each item; none are selected by default."),
            ["CleanupSelect"] = ("选择", "Select"),
            ["CleanupApplication"] = ("关联应用", "Application"),
            ["CleanupType"] = ("类型", "Type"),
            ["CleanupConfidence"] = ("可信度", "Confidence"),
            ["CleanupPath"] = ("路径或命令", "Path or command"),
            ["CleanupResult"] = ("结果", "Result"),
            ["CleanupDetails"] = ("查看可信度依据", "Confidence details"),
            ["CleanupDelete"] = ("删除勾选项…", "Delete checked items…"),
            ["CleanupClose"] = ("关闭", "Close"),
            ["CleanupNoInventory"] = ("应用清单为空或不完整；无法安全扫描或清理。请先修复扫描错误并重新整理。", "The application inventory is empty or incomplete; scanning and cleanup are disabled. Fix discovery errors and refresh first."),
            ["CleanupNoTargets"] = ("没有可扫描的真实应用。", "No real applications to scan."),
            ["CleanupScanning"] = ("正在扫描，请稍候…", "Scanning…"),
            ["CleanupWarning"] = (" 扫描未完成，已禁止删除。错误：", " Scan incomplete; deletion is disabled. Errors: "),
            ["CleanupCount"] = ("发现 {0} 个候选项。请选择要处理的项目。", "Found {0} candidates. Select items to process."),
            ["OrphanWarning"] = (" 某些无法访问的文件夹可能被扫描器跳过。", " Some inaccessible folders may have been skipped."),
            ["CleanupScanFailed"] = ("扫描失败：", "Scan failed: "),
            ["CleanupNoEvidence"] = ("无可用依据", "No details available"),
            ["CleanupDetailsTitle"] = ("可信度依据", "Confidence details"),
            ["CleanupChoose"] = ("请先勾选要删除的项目。", "Check the items you want to delete."),
            ["CleanupNoSelection"] = ("没有选择", "Nothing selected"),
            ["CleanupMore"] = ("…以及其他 {0} 项", "…and {0} more"),
            ["CleanupConfirm"] = ("确定处理所选的 {0} 项？文件将请求移入回收站；注册表和启动项可能无法撤销。命令类型会运行所显示的命令。请先核对所有勾选项。", "Process {0} selected items? Files are sent to the Recycle Bin; registry and startup changes may be irreversible. Command items run the displayed command. Review every checked item first."),
            ["CleanupConfirmTitle"] = ("确认删除", "Confirm deletion"),
            ["CleanupBackupHint"] = ("所选注册表键会先完整导出到您选择的文件夹；备份失败时不会删除任何项目。启动项及命令类型不包含在此备份中。", "Selected registry keys will first be exported in full to your chosen folder. Nothing will be deleted if backup fails. Startup items and commands are not included in this backup."),
            ["CleanupBackupTitle"] = ("注册表备份", "Registry backup"),
            ["CleanupBackupChoose"] = ("选择注册表备份文件夹", "Choose a registry backup folder"),
            ["CleanupNoBackup"] = ("所选启动项或命令没有自动备份，可能无法恢复。仍要继续吗？", "Selected startup items or commands are not automatically backed up and may not be recoverable. Continue?"),
            ["CleanupNoBackupTitle"] = ("确认无备份", "Confirm without backup"),
            ["CleanupWorking"] = ("正在备份并处理所选项目…", "Backing up and processing selected items…"),
            ["CleanupBackupFailed"] = ("备份失败，未删除任何项目：", "Backup failed; nothing was deleted: "),
            ["CleanupBackupFailedTitle"] = ("备份失败", "Backup failed"),
            ["CleanupUnverified"] = ("命令结果无法核实，请手动检查", "Command result cannot be verified; check manually"),
            ["CleanupProcessed"] = ("已处理（未进一步核验）", "Processed (not independently verified)"),
            ["CleanupFailed"] = ("失败或已取消：", "Failed or cancelled: "),
            ["CleanupSummary"] = ("已处理 {0} 项，失败或取消 {1} 项，命令结果待核实 {2} 项。", "Processed {0}, failed or cancelled {1}, commands requiring verification {2}."),
            ["CleanupBackupLocation"] = (" 注册表备份：", " Registry backup: "),
            ["CleanupPending"] = ("待审查", "Pending review"),
            ["CleanupRegistryValue"] = ("注册表值", "Registry value"),
            ["CleanupRegistryKey"] = ("注册表键", "Registry key"),
            ["CleanupFile"] = ("文件或文件夹", "File or folder"),
            ["CleanupStartup"] = ("启动项", "Startup item"),
            ["CleanupCommand"] = ("命令", "Command"),
            ["FilterTitle"] = ("进阶筛选", "Advanced filters"),
            ["FilterIntro"] = ("同一组中的条件全部满足才匹配；不同包含组之间任一匹配即可。排除组优先。留空将清除进阶筛选。", "All conditions in a group must match. Any inclusion group may match; exclusions take precedence. An empty list clears the filter."),
            ["FilterRemove"] = ("删除所选条件", "Remove selected"),
            ["FilterCancel"] = ("取消", "Cancel"),
            ["FilterApply"] = ("应用", "Apply"),
            ["FilterGroup"] = ("组", "Group"),
            ["FilterField"] = ("字段", "Field"),
            ["FilterComparison"] = ("比较方式", "Comparison"),
            ["FilterValue"] = ("值", "Value"),
            ["FilterInvert"] = ("反转", "Invert"),
            ["FilterExclude"] = ("排除组", "Exclude"),
            ["FilterEnabled"] = ("启用", "Enabled"),
            ["FilterAllFields"] = ("所有字段", "All fields"),
            ["FilterMissingValue"] = ("每个条件都需要正数组号和比较值。", "Each condition needs a positive group number and a value."),
            ["FilterMixedExclude"] = ("同一组的条件必须全部选择或全部取消“排除组”。", "Conditions in a group must have the same exclusion setting."),
            ["FilterInvalid"] = ("筛选条件无效", "Invalid filter"),
            ["TreemapTitle"] = ("应用大小树状图", "Application size treemap"),
            ["TreemapIntro"] = ("矩形面积表示估计大小。大小未知的项目不显示；这些数据可能不准确。选择项目后可返回主列表。", "Area represents estimated size. Items with unknown sizes are omitted; estimates may be inaccurate. Select an item to return to the main list."),
            ["TreemapClose"] = ("关闭", "Close"),
            ["TreemapSelect"] = ("在列表中选择", "Select in list"),
            ["TreemapPrompt"] = ("选择矩形查看应用。", "Select a rectangle to inspect an application."),
            ["TreemapEmpty"] = ("没有可用的估计大小。", "No estimated sizes are available."),
            ["ListTooLarge"] = ("列表超过 5 MB。", "The list is larger than 5 MB."),
            ["ListNoExport"] = ("没有可导出的真实应用。", "No real applications were selected for export."),
            ["ListNoFilters"] = ("列表没有筛选条件。", "The list has no filters."),
            ["ListInvalidFilters"] = ("列表包含无效或过多的筛选条件。", "The list contains invalid or too many filters."),
            ["ListUnknownField"] = ("未知筛选字段：", "Unknown filter property: "),
            ["ListUnknownComparison"] = ("未知比较方式。", "Unknown comparison method.")
        };

    public static string Text(string key) => Strings.TryGetValue(key, out var value)
        ? (_language == "en" ? value.En : value.Zh) : key;

    public static string Choose(string chinese, string english) => _language == "en" ? english : chinese;

    public static void Apply(string language)
    {
        if (language is not ("zh-CN" or "en")) throw new ArgumentException("Unsupported interface language.", nameof(language));
        _language = language;
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        if (Application.Current == null) return;
        foreach (var pair in Strings)
            Application.Current.Resources[pair.Key] = language == "en" ? pair.Value.En : pair.Value.Zh;
    }
}
