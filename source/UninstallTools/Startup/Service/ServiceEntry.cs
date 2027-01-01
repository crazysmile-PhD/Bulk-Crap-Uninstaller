#nullable enable
using System;
using System.IO;
using Klocman;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Startup.Service;

public sealed class ServiceEntry : StartupEntryBase
{
    private ServiceRegistration _registration;
    private StartMode _resumeMode = StartMode.Automatic;

    private readonly Func<ServiceRegistration, StartMode, ServiceRegistration> _setMode;
    internal StartMode Mode => _registration.Start;

    internal ServiceEntry(ServiceRegistration registration,
        Func<ServiceRegistration, StartMode, ServiceRegistration>? setMode = null)
    {
        _registration = registration;
        _setMode = setMode ?? ServiceControlManager.SetStartMode;
        ProgramName = registration.Name;
        EntryLongName = registration.DisplayName;
        ParentShortName = ParentLongName = Localisation.Startup_ShortName_Service;
        Command = registration.Command;
        CommandFilePath = ProcessCommandString(Command);
    }

    internal override bool CanRemove(RemovalLocations locations) => _registration.Exclusive && base.CanRemove(locations);

    internal override bool StartsAutomatically => _registration.Automatic;

    public override bool Disabled
    {
        get => Mode == StartMode.Disabled;
        set
        {
            if (Disabled != value) SetMode(value ? StartMode.Disabled : _resumeMode);
        }
    }

    internal void SetMode(StartMode mode)
    {
        if (mode is not (StartMode.Automatic or StartMode.Manual or StartMode.Disabled))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (Mode == mode) return;
        if (!CanModify) throw new IOException($"Cannot modify service {ProgramName}.");
        var previous = Mode;
        _registration = _setMode(_registration, mode);
        if (mode == StartMode.Disabled) _resumeMode = previous;
    }

    internal override object ReviewVersion => _registration;

    internal override void DeleteCore() => ServiceControlManager.Delete(_registration);

    public override bool StillExists() => ServiceControlManager.Matches(_registration);

    public override void CreateBackup(string backupPath)
    {
        if (!StillExists()) throw new IOException($"The service changed: {ProgramName}.");
        var path = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\services\" + ProgramName;
        var filename = PathTools.SanitizeFileName(FullLongName ?? ProgramName) + ".reg";
        RegistryBackup.Export(Path.Combine(backupPath, filename), [path]);
    }
}
