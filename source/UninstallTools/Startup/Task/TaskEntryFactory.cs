/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Xml.Linq;
using Klocman.Tools;
using Microsoft.Win32.TaskScheduler;

namespace UninstallTools.Startup.Task;

public static class TaskEntryFactory
{
    public static IEnumerable<TaskEntry> GetTaskStartupEntries()
    {
        using var folder = TaskService.Instance.RootFolder;
        using var tasks = folder.Tasks;
        foreach (var task in tasks)
        {
            TaskEntry? entry;
            using (task)
            {
                try
                {
                    var xml = task.Xml;
                    var command = SingleAction(xml);
                    if (command == null) continue;
                    entry = new TaskEntry(task.Name, task.Path, xml, task.Enabled, command);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Trace.WriteLine(ex);
                    continue;
                }
            }
            yield return entry;
        }
    }

    // Deleting a task deletes every action. A match for a single executable in
    // a multi-action task must never claim ownership of the rest.
    internal static ProcessStartCommand? SingleAction(string xml)
    {
        var root = XDocument.Parse(xml).Root;
        if (root == null || root.Name.Namespace == XNamespace.None) return null;
        var ns = root.Name.Namespace;
        var actions = root.Elements(ns + "Actions").SelectMany(x => x.Elements()).Take(2).ToArray();
        if (actions.Length != 1 || actions[0].Name != ns + "Exec") return null;
        var command = actions[0].Element(ns + "Command")?.Value;
        return string.IsNullOrWhiteSpace(command) ? null :
            new ProcessStartCommand(command, actions[0].Element(ns + "Arguments")?.Value ?? string.Empty);
    }
}
