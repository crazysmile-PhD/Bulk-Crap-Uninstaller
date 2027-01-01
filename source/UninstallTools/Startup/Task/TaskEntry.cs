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

    internal override object ReviewVersion => _registration;

    internal override void DeleteCore() => ScheduledTasks.Delete(_registration);

    public override bool StillExists() => ScheduledTasks.Matches(_registration);

    public override void CreateBackup(string backupPath)
    {
        var name = PathTools.SanitizeFileName(ParentShortName + " - " + EntryLongName);
        // Leave room for the extension and a collision suffix within a Windows file name.
        if (name.Length > 235) name = name[..(char.IsHighSurrogate(name[234]) ? 234 : 235)];
        LocalFile.CreateUnique(Path.Combine(backupPath, name + ".xml"), stream =>
        {
            using var output = new StreamWriter(stream, Encoding.Unicode, leaveOpen: true);
            output.Write(_registration.Xml);
        });
    }
}
