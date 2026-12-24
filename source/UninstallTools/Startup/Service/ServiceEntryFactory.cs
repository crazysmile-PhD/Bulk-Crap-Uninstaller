/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Security;
using Klocman;
using Klocman.Tools;

namespace UninstallTools.Startup.Service;

internal sealed record ServiceRegistration(string Name, string DisplayName, string Type, string Command, string StartMode)
{
    internal bool Automatic => StartMode == "Auto";
    internal bool Exclusive => Type == "Own Process" && StartMode is "Auto" or "Disabled" or "Manual";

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

    internal static IEnumerable<ServiceRegistration> ReadRegistrations()
    {
        // Reading the enabled state while painting or sorting a row used to issue a WMI
        // request per property access. Capture every field in the same forward-only query.
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        using var searcher = new ManagementObjectSearcher(@"root\CIMV2",
            "SELECT Name, DisplayName, ServiceType, PathName, StartMode FROM Win32_Service",
            new System.Management.EnumerationOptions { Rewindable = false, ReturnImmediately = true });
        using var services = searcher.Get();
        foreach (ManagementBaseObject service in services)
        {
            ServiceRegistration? registration;
            using (service) registration = Read(service);
            if (registration != null && IsApplicationService(registration.Type, registration.Command, windows))
                yield return registration;
        }
    }

    internal static bool IsApplicationService(string type, string command, string windowsDirectory) =>
        type is "Own Process" or "Share Process" && !string.IsNullOrWhiteSpace(windowsDirectory) &&
        ProcessStartCommand.TryParse(command, out var program) &&
        WindowsCommands.IsDrivePath(program.FileName) &&
        program.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !PathTools.IsFilesystemPathInsideBasePath(windowsDirectory, program.FileName, true);

    private static ServiceRegistration? Read(ManagementBaseObject service) =>
        service["Name"] is string name && service["PathName"] is string command &&
        service["ServiceType"] is string type && service["StartMode"] is string startMode
            ? new ServiceRegistration(name, service["DisplayName"] as string ?? name, type, command, startMode)
            : null;

    internal static bool Matches(ServiceRegistration expected)
    {
        try
        {
            using var service = Open(expected.Name);
            return Read(service) == expected;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotFound) { return false; }
    }

    internal static ServiceRegistration SetAutomatic(ServiceRegistration expected, bool enabled)
    {
        using var service = Open(expected.Name);
        Verify(expected, service);
        using var parameters = service.GetMethodParameters("ChangeStartMode");
        parameters["StartMode"] = enabled ? "Automatic" : "Disabled";
        Invoke(service, "ChangeStartMode", parameters);
        return expected with { StartMode = enabled ? "Auto" : "Disabled" };
    }

    internal static void Delete(ServiceRegistration expected)
    {
        using var service = Open(expected.Name);
        Verify(expected, service);
        if (service["State"] is not "Stopped")
            throw new IOException($"The service is not stopped: {expected.Name}");
        Invoke(service, "Delete", null);
    }

    private static void Verify(ServiceRegistration expected, ManagementObject service) =>
        expected.Verify(Read(service) ?? throw new IOException($"Cannot verify service {expected.Name}."));

    private static void Invoke(ManagementObject service, string method, ManagementBaseObject? parameters)
    {
        using var result = service.InvokeMethod(method, parameters, new InvokeMethodOptions { Timeout = TimeSpan.FromMinutes(1) });
        if (result?["ReturnValue"] is not uint status) throw new ManagementException("No service status returned.");
        if (status == 2) throw new SecurityException("Access to the service was denied.");
        if (status != 0) throw new ManagementException($"{method} failed with service status {status}.");
    }

    private static ManagementObject Open(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.AsSpan().ContainsAny('\\', '/', '\''))
            throw new ArgumentException("Invalid service name.", nameof(name));
        return new ManagementObject(@"root\CIMV2", $"Win32_Service.Name='{name}'",
            new ObjectGetOptions { Timeout = TimeSpan.FromMinutes(1) });
    }
}
