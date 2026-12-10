using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UninstallTools;

namespace BCU.Wpf.Services;

public enum ScriptExportKind { Batch, StorePowerShell }
public sealed record ScriptExportSkip(ApplicationUninstallerEntry Entry, string Reason);
public sealed record ScriptExportPlan(ScriptExportKind Kind, string Content,
    IReadOnlyList<ApplicationUninstallerEntry> Included, IReadOnlyList<ScriptExportSkip> Skipped);

/// <summary>Creates reviewable plans and writes scripts. This service never executes them.</summary>
public static class ScriptExportService
{
    private static readonly HashSet<string> Interpreters = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe",
        "rundll32.exe", "regsvr32.exe", "bash.exe", "sh.exe", "wt.exe", "explorer.exe"
    };
    private static readonly Regex PackageFullName = new(
        @"\A[A-Za-z0-9.-]+_([0-9]{1,5})\.([0-9]{1,5})\.([0-9]{1,5})\.([0-9]{1,5})_(?:x86|x64|arm|arm64|neutral)_[A-Za-z0-9.-]*_[A-Za-z0-9]{13}\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex MsiUninstallArguments = new(
        @"\A/(?:x|uninstall)\s*\{[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}(?:\s+/(?:q|qn|qb|quiet|passive|norestart))*\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static string T(string chinese, string english) => AppLocalization.Choose(chinese, english);

    public static ScriptExportPlan CreateBatchPlan(IEnumerable<ApplicationUninstallerEntry> entries, bool preferQuiet = false)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var included = new List<ApplicationUninstallerEntry>();
        var skipped = new List<ScriptExportSkip>();
        var previews = new List<string>();
        var lines = new List<string>
        {
            "@echo off", "setlocal DisableDelayedExpansion",
            "echo This script will run the following uninstallers. Review every command."
        };
        foreach (var entry in entries)
        {
            var reason = EligibilityError(entry);
            if (reason == null && entry.UninstallerKind is UninstallerType.StoreApp or UninstallerType.Steam or UninstallerType.Oculus or UninstallerType.WindowsFeature or UninstallerType.WindowsUpdate)
                reason = T("此应用类型需要专用卸载流程。", "This application type requires its own supported removal workflow.");
            if (reason != null) { skipped.Add(new ScriptExportSkip(entry, reason)); continue; }

            var command = preferQuiet && !string.IsNullOrWhiteSpace(entry.QuietUninstallString)
                ? entry.QuietUninstallString : entry.UninstallString;
            string executable, arguments;
            bool accepted;
            try { accepted = TrySplitExecutable(command, out executable, out arguments, out reason); }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                accepted = false;
                executable = arguments = null;
                reason = T("卸载命令包含无效路径。", "The uninstall command contains an invalid path.");
            }
            if (!accepted)
            {
                skipped.Add(new ScriptExportSkip(entry, reason));
                continue;
            }
            var powerShell = BuildProcessCommand(executable, arguments);
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(powerShell));
            var line = "\"%SystemRoot%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -EncodedCommand " + encoded;
            var preview = "\"%SystemRoot%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\" -NoProfile -NonInteractive -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(BuildProcessCommand(executable, arguments, previewOnly: true)));
            if (line.Length > 7000 || preview.Length > 7000) { skipped.Add(new ScriptExportSkip(entry, T("命令过长，无法写入批次文件。", "The command is too long for a Windows batch line."))); continue; }
            included.Add(entry);
            previews.Add(preview);
            previews.Add("if errorlevel 1 exit /b 1");
            lines.Add(line + "\r\nif errorlevel 1 set \"failed=1\"");
        }
        lines.InsertRange(3, previews.Concat(new[] { "choice /C YN /N /M \"Continue? [Y/N] \"", "if errorlevel 2 exit /b 1223", "set \"failed=0\"" }));
        lines.Add("if \"%failed%\"==\"1\" exit /b 1");
        lines.Add("exit /b 0");
        return new ScriptExportPlan(ScriptExportKind.Batch, string.Join("\r\n", lines) + "\r\n", included, skipped);
    }

    public static ScriptExportPlan CreateStorePlan(IEnumerable<ApplicationUninstallerEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var included = new List<ApplicationUninstallerEntry>();
        var skipped = new List<ScriptExportSkip>();
        var previews = new List<string>();
        var lines = new List<string>
        {
            "# Removes the specified Appx packages for the current user, not provisioned packages.",
            "# Review the package names below before running this script.",
            "$answer = Read-Host 'Remove these packages for the current user? Type YES to continue'",
            "if ($answer -cne 'YES') { exit 1223 }", "$failed = $false"
        };
        foreach (var entry in entries)
        {
            var reason = EligibilityError(entry);
            if (reason == null && entry.UninstallerKind != UninstallerType.StoreApp)
                reason = T("此项目不是 Microsoft Store 应用。", "This is not a Microsoft Store application.");
            if (reason == null && !IsValidPackageName(entry.Comment))
                reason = T("需要有效的完整 Appx 包名。", "A valid full Appx package name is required.");
            if (reason != null) { skipped.Add(new ScriptExportSkip(entry, reason)); continue; }
            included.Add(entry);
            previews.Add("Write-Host '" + entry.Comment + "'");
            // Full package names are checked against a strict ASCII grammar above.
            lines.Add("try { Remove-AppxPackage -Package '" + entry.Comment + "' -ErrorAction Stop } catch { Write-Error $_; $failed = $true }");
        }
        lines.InsertRange(2, previews);
        lines.Add("if ($failed) { exit 1 }");
        lines.Add("exit 0");
        return new ScriptExportPlan(ScriptExportKind.StorePowerShell, string.Join("\r\n", lines) + "\r\n", included, skipped);
    }

    public static void WriteBatch(string path, ScriptExportPlan plan) => Write(path, plan, ScriptExportKind.Batch);
    public static void WriteStore(string path, ScriptExportPlan plan) => Write(path, plan, ScriptExportKind.StorePowerShell);

    private static void Write(string path, ScriptExportPlan plan, ScriptExportKind expected)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Kind != expected) throw new ArgumentException(T("脚本类型与目标文件不一致。", "The script type does not match the requested file."), nameof(plan));
        if (plan.Included.Count == 0) throw new InvalidOperationException(T("没有可导出的受支持应用。", "No supported applications were selected."));
        // Both formats are ASCII-only; no BOM is written, so cmd.exe can parse the batch header.
        File.WriteAllText(path, plan.Content, Encoding.ASCII);
    }

    private static string EligibilityError(ApplicationUninstallerEntry entry) => entry switch
    {
        null => T("缺少项目。", "The entry is missing."),
        DemoApplicationEntry => T("不能导出示例应用。", "Example applications cannot be exported."),
        { IsProtected: true } => T("不能导出受保护的应用。", "Protected applications cannot be exported."),
        { SystemComponent: true } => T("不能导出系统组件。", "System components cannot be exported."),
        { IsValid: false } => T("不能导出无效应用。", "Invalid applications cannot be exported."),
        { UninstallerKind: UninstallerType.SimpleDelete } => T("不支持文件夹删除。", "Folder deletion is not supported."),
        _ => null
    };

    private static bool TrySplitExecutable(string command, out string executable, out string arguments, out string error)
    {
        executable = arguments = null;
        error = T("需要可直接执行的完整路径 .exe 命令。", "A directly executable, fully qualified .exe command is required.");
        if (string.IsNullOrWhiteSpace(command) || command.Any(c => char.IsControl(c) ||
                char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) return false;
        var value = command.Trim();
        if (value.StartsWith('"'))
        {
            var end = value.IndexOf('"', 1);
            if (end < 0 || (end + 1 < value.Length && !char.IsWhiteSpace(value[end + 1]))) return false;
            executable = value.Substring(1, end - 1);
            arguments = value.Substring(end + 1).TrimStart();
        }
        else
        {
            var split = value.IndexOfAny(new[] { ' ', '\t' });
            executable = split < 0 ? value : value.Substring(0, split);
            arguments = split < 0 ? "" : value.Substring(split).TrimStart();
        }
        if (executable.IndexOfAny(new[] { '%', '"', '\'', '\0' }) >= 0) return false;
        if (string.Equals(executable, "msiexec", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(executable, "msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            executable = "@system-msiexec@";
            return ValidateMsiArguments(arguments, out error);
        }
        if (!Path.IsPathFullyQualified(executable) || executable.StartsWith("\\\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
        var name = Path.GetFileName(executable);
        if (Interpreters.Contains(name)) { error = T("不支持 shell 和脚本解释器。", "Shells and script interpreters are not supported."); return false; }
        if (string.Equals(name, "msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.Equals(Path.GetFullPath(executable), Path.Combine(Environment.SystemDirectory, "msiexec.exe"), StringComparison.OrdinalIgnoreCase))
            { error = T("仅支持系统 Windows Installer 程序。", "Only the system Windows Installer executable is supported."); return false; }
            executable = "@system-msiexec@";
            return ValidateMsiArguments(arguments, out error);
        }
        return true;
    }

    private static bool ValidateMsiArguments(string arguments, out string error)
    {
        error = T("仅支持含明确产品代码和受支持参数的 MSI 卸载。", "Only an explicit MSI product-code uninstall with supported switches can be exported.");
        return MsiUninstallArguments.IsMatch(arguments);
    }

    private static string BuildProcessCommand(string executable, string arguments, bool previewOnly = false)
    {
        var exe = executable == "@system-msiexec@" ? "[IO.Path]::Combine([Environment]::SystemDirectory,'msiexec.exe')" : DecodeLiteral(executable);
        var arg = DecodeLiteral(arguments);
        var header = "$ErrorActionPreference='Stop'; $exe=" + exe + "; $arg=" + arg +
            "; Write-Host ('{0} {1}' -f $exe,$arg); ";
        return previewOnly ? header : header +
            "if ($arg.Length -eq 0) { $p=Start-Process -FilePath $exe -Wait -PassThru } " +
            "else { $p=Start-Process -FilePath $exe -ArgumentList $arg -Wait -PassThru }; " +
            "if ($p.ExitCode -ne 0) { exit 1 }";
    }

    private static string DecodeLiteral(string text) =>
        "[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) + "'))";

    private static bool IsValidPackageName(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 255) return false;
        var match = PackageFullName.Match(value);
        return match.Success && Enumerable.Range(1, 4).All(i => ushort.TryParse(match.Groups[i].Value, out _));
    }
}
