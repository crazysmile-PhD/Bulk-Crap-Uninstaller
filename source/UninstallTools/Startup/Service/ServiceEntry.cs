/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System.IO;
using Klocman;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Startup.Service;

public sealed class ServiceEntry : StartupEntryBase
{
    private ServiceRegistration _registration;

    internal ServiceEntry(ServiceRegistration registration)
    {
        _registration = registration;
        ProgramName = registration.Name;
        EntryLongName = registration.DisplayName;
        ParentShortName = ParentLongName = Localisation.Startup_ShortName_Service;
        Command = registration.Command;
        CommandFilePath = ProcessCommandString(Command);
        FillInformationFromFile(CommandFilePath);
    }

    // A shared host can implement several services. Leave it to the Services console.
    internal override bool CanRemove(RemovalLocations locations) => _registration.Exclusive && base.CanRemove(locations);

    public override bool Disabled
    {
        get => !_registration.Automatic;
        set
        {
            if (Disabled == value) return;
            if (!CanModify) throw new IOException($"Cannot modify service {ProgramName}.");
            _registration = ServiceEntryFactory.SetAutomatic(_registration, !value);
        }
    }

    internal override void DeleteCore() => ServiceEntryFactory.Delete(_registration);

    public override bool StillExists() => ServiceEntryFactory.Matches(_registration);

    public override void CreateBackup(string backupPath)
    {
        if (!StillExists()) throw new IOException($"The service changed: {ProgramName}.");
        var path = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\services\" + ProgramName;
        var filename = PathTools.SanitizeFileName(FullLongName ?? ProgramName) + ".reg";
        RegistryBackup.Export(Path.Combine(backupPath, filename), [path]);
    }
}
