using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.IO;
using System.Linq;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstallerTests;

// Read the runner's own provider results. Log counts only, never names or commands.
internal static class StartupProbe
{
    internal static int Read()
    {
        var start = Stopwatch.StartNew();
        var records = ServiceEntryFactory.ReadRegistrations();
        var query = start.ElapsedMilliseconds;
        start.Restart();
        var services = records.Select(item => new ServiceEntry(item)).ToArray();
        var scan = start.ElapsedMilliseconds;
        start.Restart();
        var active = 0;
        for (var i = 0; i < 100; i++)
            foreach (var service in services)
                if (!service.Disabled) active++;
        var paint = start.Elapsed.TotalMilliseconds;
        if (active != 100 * services.Count(item => !item.Disabled))
            throw new InvalidDataException("The displayed startup state changed within one inventory.");
        start.Restart();
        var jobs = TaskEntryFactory.GetTaskStartupEntries().ToArray();
        var tasks = start.ElapsedMilliseconds;
        Console.WriteLine($"Application services: {services.Length} queried in {query}ms, materialized in {scan}ms, 100 passes over startup modes in {paint:F3}ms. Scheduled tasks: {jobs.Length} in {tasks}ms.");
        start.Restart();
        var reference = ReadReferenceServices();
        var referenceTime = start.ElapsedMilliseconds;
        var actual = records.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = reference.Except(actual, StringComparer.OrdinalIgnoreCase).Count();
        var extra = actual.Except(reference, StringComparer.OrdinalIgnoreCase).Count();
        Console.WriteLine($"WMI reference: {reference.Count} in {referenceTime}ms. Missing: {missing}, extra: {extra}.");
        if (missing != 0 || extra != 0 || actual.Count != records.Count)
            throw new InvalidDataException("The two read-only service inventories did not match.");
        return 0;
    }

    private static HashSet<string> ReadReferenceServices()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var query = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Name, ServiceType, PathName FROM Win32_Service");
        using var results = query.Get();
        foreach (ManagementBaseObject row in results)
        {
            using (row)
            {
                if (row["Name"] is not string name || row["PathName"] is not string path) continue;
                var type = row["ServiceType"] switch
                {
                    "Own Process" => ServiceHost.Own,
                    "Share Process" => ServiceHost.Shared,
                    _ => default
                };
                if (ServiceEntryFactory.IsApplicationService(type, path, windows)) names.Add(name);
            }
        }
        return names;
    }
}
