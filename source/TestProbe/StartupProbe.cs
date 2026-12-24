using System;
using System.Diagnostics;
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
        var records = ServiceEntryFactory.ReadRegistrations().ToArray();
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
        return 0;
    }
}
