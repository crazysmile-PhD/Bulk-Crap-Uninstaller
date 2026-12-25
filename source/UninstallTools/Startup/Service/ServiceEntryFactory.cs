/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Startup.Service;

internal sealed record ServiceRegistration(string Name, string DisplayName, ServiceHost Type, string Command,
    StartMode Start, string Account)
{
    internal bool Automatic => Start == StartMode.Automatic;
    internal bool Exclusive => Type == ServiceHost.Own && Start is StartMode.Automatic or StartMode.Disabled or StartMode.Manual;

    internal void Verify(ServiceRegistration current)
    {
        if (!Exclusive || this != current ||
            !ServiceEntryFactory.IsApplicationService(Type, Command, Environment.GetFolderPath(Environment.SpecialFolder.Windows)))
            throw new IOException($"The service is shared or its configuration changed: {Name}");
    }
}

internal static class ServiceEntryFactory
{
    internal static IEnumerable<ServiceEntry> GetServiceEntries()
    {
        foreach (var registration in ReadRegistrations())
            yield return new ServiceEntry(registration);
    }

    internal static List<ServiceRegistration> ReadRegistrations() =>
        ServiceControlManager.ReadApplications(Environment.GetFolderPath(Environment.SpecialFolder.Windows));

    internal static bool IsApplicationService(ServiceHost type, string command, string windowsDirectory) =>
        type is ServiceHost.Own or ServiceHost.Shared && !string.IsNullOrWhiteSpace(windowsDirectory) &&
        ProcessStartCommand.TryParse(command, out var program) &&
        WindowsCommands.IsDrivePath(program.FileName) &&
        program.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !PathTools.IsFilesystemPathInsideBasePath(windowsDirectory, program.FileName, true);
}
