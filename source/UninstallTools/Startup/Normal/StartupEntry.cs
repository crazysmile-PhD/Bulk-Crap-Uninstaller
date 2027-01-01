#nullable enable
using System;
using System.IO;
using Klocman;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Startup.Normal;

public sealed class StartupEntry : StartupEntryBase
{
    private bool _disabled;

    internal StartupEntry(StartupPointData point, string name, string value, RegistryValueKind kind, byte[]? approval,
        FileSystemGuard.Identity? shortcut = null)
        : this(point, name, value, kind, approval is { Length: > 0 } && (approval[0] & 1) != 0, shortcut)
    {
        Approval = approval;
    }

    internal StartupEntry(StartupPointData point, string name, string value, RegistryValueKind kind, bool disabled,
        FileSystemGuard.Identity? shortcut = null)
    {
        Point = point;
        EntryLongName = name;
        ParentShortName = point.Name;
        ParentLongName = point.Path;
        RawValue = value;
        ValueKind = kind;
        _disabled = disabled;
        Shortcut = shortcut;
        Command = kind == RegistryValueKind.ExpandString ? Environment.ExpandEnvironmentVariables(value) : value;
        CommandFilePath = ProcessCommandString(Command);
        ProgramName = DisplayNameAt(point);
    }

    private string DisplayNameAt(StartupPointData point)
    {
        var name = point.IsRegKey ? EntryLongName : Path.GetFileNameWithoutExtension(EntryLongName);
        return string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(CommandFilePath) ?? EntryLongName : name;
    }

    internal StartupPointData Point { get; private set; }
    internal string RawValue { get; }
    internal RegistryValueKind ValueKind { get; }
    internal FileSystemGuard.Identity? Shortcut { get; private set; }
    internal byte[]? Approval { get; private set; }
    internal override object ReviewVersion => (ValueKind, RawValue, Shortcut, Disabled,
        Approval == null ? null : Convert.ToHexString(Approval));

    public bool IsRegKey => Point.IsRegKey;
    public bool IsRunOnce => Point.IsRunOnce;

    public override bool Disabled
    {
        get => _disabled;
        set
        {
            if (value == _disabled) return;
            Approval = StartupEntryManager.SetDisabled(this, value);
            _disabled = value;
        }
    }

    public bool AllUsers
    {
        get => Point.AllUsers;
        set
        {
            if (Point.AllUsers != value) StartupEntryManager.SetAllUsers(this, value);
        }
    }

    internal void Moved(StartupPointData point, FileSystemGuard.Identity? shortcut, byte[]? approval)
    {
        Approval = approval;
        Point = point;
        ProgramName = DisplayNameAt(point);
        Shortcut = shortcut;
        ParentLongName = point.Path;
        ParentShortName = point.Name;
    }

    internal override void DeleteCore() => StartupEntryManager.Delete(this);
    public override bool StillExists() => StartupEntryManager.Matches(this);
    public override void CreateBackup(string backupPath) => StartupEntryManager.CreateBackup(this, backupPath);
}
