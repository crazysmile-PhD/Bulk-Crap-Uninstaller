/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Klocman.Tools;

namespace UninstallTools.Startup.Task;

public static class TaskEntryFactory
{
    public static IEnumerable<TaskEntry> GetTaskStartupEntries()
    {
        foreach (var task in ScheduledTasks.Read())
            if (SingleAction(task.Xml) is { } command)
                yield return new TaskEntry(task, command);
    }

    // Deleting a task deletes every action. A match for a single executable in
    // a multi-action task must never claim ownership of the rest.
    internal static ProcessStartCommand? SingleAction(string xml)
    {
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
        });
        var root = XDocument.Load(reader).Root;
        if (root == null || root.Name.LocalName != "Task" || root.Name.Namespace == XNamespace.None) return null;
        var ns = root.Name.Namespace;
        var actions = root.Elements(ns + "Actions").SelectMany(x => x.Elements()).Take(2).ToArray();
        if (actions.Length != 1 || actions[0].Name != ns + "Exec") return null;
        var programs = actions[0].Elements(ns + "Command").Take(2).ToArray();
        if (programs.Length != 1 || programs[0].HasElements) return null;
        var command = programs[0].Value;
        return string.IsNullOrWhiteSpace(command) ? null :
            new ProcessStartCommand(command, actions[0].Element(ns + "Arguments")?.Value ?? string.Empty);
    }
}
