/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.IO;
using Klocman.Tools;
using Microsoft.Win32.TaskScheduler;
using UninstallTools.Properties;
using ScheduledTask = Microsoft.Win32.TaskScheduler.Task;

namespace UninstallTools.Startup.Task;

public sealed class TaskEntry : StartupEntryBase
{
    private readonly string _path;
    private string _xml;
    private bool _disabled;

    internal TaskEntry(string name, string path, string xml, bool enabled, ProcessStartCommand command)
    {
        _path = path;
        _xml = xml;
        _disabled = !enabled;
        ProgramName = name;
        Command = command.ToCommandLine();
        CommandFilePath = Environment.ExpandEnvironmentVariables(command.FileName);
        ParentShortName = Localisation.Startup_ShortName_Task;
        ParentLongName = ParentShortName + path;
        EntryLongName = name;
        FillInformationFromFile(CommandFilePath);
    }

    public override bool Disabled
    {
        get => _disabled;
        set
        {
            if (value == _disabled) return;
            using var task = OpenReviewed();
            task.Enabled = !value;
            _xml = task.Xml;
            _disabled = value;
        }
    }

    private ScheduledTask OpenReviewed()
    {
        var task = TaskService.Instance.GetTask(_path);
        try
        {
            if (task != null && string.Equals(task.Path, _path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(task.Xml, _xml, StringComparison.Ordinal)) return task;
            throw new IOException($"The startup task is missing or changed: {_path}");
        }
        catch
        {
            task?.Dispose();
            throw;
        }
    }

    internal override void DeleteCore()
    {
        using var task = OpenReviewed();
        using var folder = task.Folder;
        folder.DeleteTask(task.Name, true);
    }

    public override bool StillExists()
    {
        using var task = TaskService.Instance.GetTask(_path);
        return task != null && string.Equals(task.Xml, _xml, StringComparison.Ordinal);
    }

    public override void CreateBackup(string backupPath)
    {
        var name = PathTools.SanitizeFileName(ParentShortName + " - " + EntryLongName) + ".xml";
        File.WriteAllText(Path.Combine(backupPath, name), _xml);
    }
}
