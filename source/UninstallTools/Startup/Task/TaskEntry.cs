/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.IO;
using Klocman.Tools;
using Klocman;
using System.Text;
using UninstallTools.Properties;

namespace UninstallTools.Startup.Task;

public sealed class TaskEntry : StartupEntryBase
{
    private TaskRegistration _registration;

    internal TaskEntry(TaskRegistration registration, ProcessStartCommand command)
    {
        _registration = registration;
        ProgramName = EntryLongName = registration.Name;
        Command = command.ToString();
        CommandFilePath = Environment.ExpandEnvironmentVariables(command.FileName);
        ParentLongName = ParentShortName = Localisation.Startup_ShortName_Task;
        FillInformationFromFile(CommandFilePath);
    }

    public override bool Disabled
    {
        get => !_registration.Enabled;
        set
        {
            if (value == Disabled) return;
            if (!CanModify) throw new IOException($"Cannot modify task {ProgramName}.");
            _registration = ScheduledTasks.SetEnabled(_registration, !value);
        }
    }

    internal override void DeleteCore() => ScheduledTasks.Delete(_registration);

    public override bool StillExists() => ScheduledTasks.Matches(_registration);

    public override void CreateBackup(string backupPath)
    {
        var name = PathTools.SanitizeFileName(ParentShortName + " - " + EntryLongName) + ".xml";
        LocalFile.Replace(Path.Combine(backupPath, name), stream =>
        {
            // IRegisteredTask.Xml declares UTF-16.
            using var output = new StreamWriter(stream, Encoding.Unicode, leaveOpen: true);
            output.Write(_registration.Xml);
        });
    }
}
