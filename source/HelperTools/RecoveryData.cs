using System;
using System.Collections.Generic;
using System.IO;

namespace Klocman;

internal static class RecoveryData
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".asd", ".wbk", ".bak", ".bkp", ".bkup", ".backup", ".autosave", ".sav", ".save", ".swp", ".swo",
        ".doc", ".docx", ".docm", ".xls", ".xlsx", ".xlsm", ".xlsb", ".ppt", ".pptx", ".pptm",
        ".odt", ".ods", ".odp", ".rtf", ".pdf", ".pages", ".numbers", ".keynote", ".one",
        ".sln", ".slnx", ".csproj", ".vcxproj", ".vbproj", ".fsproj", ".code-workspace",
        ".psd", ".ai", ".kra", ".blend", ".dwg", ".prproj", ".aep", ".aup", ".aup3", ".aup3-wal",
        ".aup3-shm", ".kdbx", ".pst", ".sublime_session"
    };

    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".hg", ".svn", "Documents", "My Documents", "Project", "Projects", "Workspaces",
        "Saved Games", "Save Games", "SaveGames", "SaveData", "Saves", "TabState", "SessionData",
        "Session Storage", "workspaceStorage", "Session Backups", "sessionstore.jsonlz4", "sessionstore.js",
        "文件", "專案", "项目", "存檔", "存档"
    };

    private static readonly string[] Markers =
    [
        "unsaved", "autorecover", "autosave", "recovery", "recovered", "backup", "draft",
        "未儲存", "未保存", "自動儲存", "自动保存", "自動復原", "自动恢复", "備份", "备份", "草稿"
    ];

    internal static bool IsProtectedPath(string path, string? documentsRoot = null)
    {
        for (string? current = Path.TrimEndingDirectorySeparator(path); !string.IsNullOrEmpty(current);
             current = Path.GetDirectoryName(current))
        {
            var name = Path.GetFileName(current);
            // Only a verified individual file can supply the exact known Documents boundary.
            // A nested Documents, Backup, recovery folder or ordinary name match still blocks cleanup.
            if (string.Equals(current, documentsRoot, StringComparison.OrdinalIgnoreCase) &&
                (name.Equals("Documents", StringComparison.OrdinalIgnoreCase) ||
                 name.Equals("My Documents", StringComparison.OrdinalIgnoreCase) || name == "文件")) break;
            if (IsProtectedName(name)) return true;
            if (RemovalLocations.Default.IsRoot(current)) break;
        }
        return false;
    }

    internal static bool IsProtectedEntry(FileSystemInfo entry)
    {
        if (!IsProtectedName(entry.Name)) return false;
        // A compiled module can mention "unsaved" in its *code* name. Only
        // recognize CPython cache records, never source files or saved sessions.
        if (entry is not FileInfo file || !file.Extension.Equals(".pyc", StringComparison.OrdinalIgnoreCase) ||
            !file.Name.Contains(".cpython-", StringComparison.Ordinal) ||
            !file.FullName.Contains(@"\__pycache__\", StringComparison.OrdinalIgnoreCase) ||
            !file.FullName.Contains(@"\Cache\", StringComparison.OrdinalIgnoreCase) ||
            FileSystemGuard.HasLink(file.FullName)) return true;
        using var stream = File.OpenRead(file.FullName);
        if (stream.Length <= 17) return true;
        Span<byte> header = stackalloc byte[17];
        stream.ReadExactly(header);
        // CPython magic trailer, PEP 552 flags and marshalled code object tag.
        return header[2] != 13 || header[3] != 10 || header[4] is not (0 or 1 or 3) ||
            header[5] != 0 || header[6] != 0 || header[7] != 0 || (header[16] & 0x7f) != 'c';
    }

    private static bool IsProtectedName(string name)
    {
        if (Names.Contains(name) || Extensions.Contains(Path.GetExtension(name)) ||
            name is [.., '~'] || name.StartsWith("~$", StringComparison.Ordinal) ||
            name.Contains(".bak.", StringComparison.OrdinalIgnoreCase)) return true;
        var normalized = name.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal);
        foreach (var marker in Markers)
            if (normalized.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
