/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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
        ProgramName = point.IsRegKey ? name : Path.GetFileNameWithoutExtension(name);
        CommandFilePath = ProcessCommandString(Command);
        if (!string.IsNullOrEmpty(CommandFilePath)) FillInformationFromFile(CommandFilePath);
        if (string.IsNullOrEmpty(ProgramName)) ProgramName = ProgramNameTrimmed ?? name;
        if (string.IsNullOrEmpty(ProgramNameTrimmed))
            ProgramNameTrimmed = StringTools.StripStringFromVersionNumber(ProgramName);
    }

    internal StartupPointData Point { get; private set; }
    internal string RawValue { get; }
    internal RegistryValueKind ValueKind { get; }
    internal FileSystemGuard.Identity? Shortcut { get; private set; }
    public bool IsRegKey => Point.IsRegKey;
    public bool IsRunOnce => Point.IsRunOnce;

    public override bool Disabled
    {
        get => _disabled;
        set
        {
            if (value == _disabled) return;
            StartupEntryManager.SetDisabled(this, value);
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

    internal void Moved(StartupPointData point, FileSystemGuard.Identity? shortcut)
    {
        Point = point;
        Shortcut = shortcut;
        ParentLongName = point.Path;
        ParentShortName = point.Name;
    }

    internal override void DeleteCore() => StartupEntryManager.Delete(this);
    public override bool StillExists() => StartupEntryManager.Matches(this);
    public override string ToLongString() => $"{ProgramName} | {Company} | {ParentLongName} | {Command}";
    public override void CreateBackup(string backupPath) => StartupEntryManager.CreateBackup(this, backupPath);
}
