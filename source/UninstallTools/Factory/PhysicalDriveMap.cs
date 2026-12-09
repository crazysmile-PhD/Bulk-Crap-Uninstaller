#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;

namespace UninstallTools.Factory
{
    internal sealed class PhysicalDriveMap
    {
        private readonly Lazy<Dictionary<string, int>> _diskByRoot;

        internal PhysicalDriveMap() : this(() => BuildIndex(
            ReadAssociations("SELECT Antecedent, Dependent FROM Win32_DiskDriveToDiskPartition"),
            ReadAssociations("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition")))
        {
        }

        internal PhysicalDriveMap(Func<Dictionary<string, int>> readIndex)
        {
            _diskByRoot = new Lazy<Dictionary<string, int>>(readIndex);
        }

        internal IList<IList<T>> Group<T>(IList<T> items, Func<T, string> getRoot)
        {
            if (items.Count == 0)
                return [];
            if (items.Count == 1)
                return [items];

            try
            {
                var locations = items.Select(item => (Item: item, Root: getRoot(item))).ToArray();
                var firstRoot = locations[0].Root;
                if (locations.All(location => string.Equals(location.Root, firstRoot, StringComparison.OrdinalIgnoreCase)))
                    return [items];

                var diskByRoot = _diskByRoot.Value;
                if (diskByRoot.Count == 0)
                    return [items];

                return locations.GroupBy(location => diskByRoot.GetValueOrDefault(location.Root, int.MaxValue))
                    .OrderBy(group => group.Key)
                    .Select(group => (IList<T>)group.Select(location => location.Item).ToList()).ToList();
            }
            catch (SystemException ex) when (ex is not OperationCanceledException)
            {
                Trace.WriteLine("Could not group scan items by physical disk: " + ex);
                return [items];
            }
        }

        internal static Dictionary<string, int> BuildIndex(
            IEnumerable<(string Antecedent, string Dependent)> diskPartitions,
            IEnumerable<(string Antecedent, string Dependent)> logicalDisks)
        {
            var groups = logicalDisks.Join(diskPartitions, logical => logical.Antecedent, disk => disk.Dependent,
                    (logical, disk) => (Disk: disk.Antecedent, Logical: logical.Dependent), StringComparer.OrdinalIgnoreCase)
                .GroupBy(link => link.Disk, link => link.Logical, StringComparer.OrdinalIgnoreCase);

            var diskByRoot = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var diskIndex = 0;
            foreach (var group in groups)
            {
                foreach (var logicalDisk in group)
                {
                    // WMI supplies a reference ending in Win32_LogicalDisk.DeviceID="C:".
                    const string assignment = "=\"";
                    var separator = logicalDisk.LastIndexOf(assignment, StringComparison.Ordinal);
                    if (separator < 0) continue;
                    var value = logicalDisk.AsSpan(separator + assignment.Length);
                    if (value.Length > 1 && value[^1] == '"')
                        diskByRoot.TryAdd(string.Concat(value[..^1], @"\"), diskIndex);
                }
                diskIndex++;
            }
            return diskByRoot;
        }

        private static List<(string Antecedent, string Dependent)> ReadAssociations(string query)
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2", query);
            using var results = searcher.Get();
            var links = new List<(string, string)>();
            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    if (result["Antecedent"] is string antecedent && result["Dependent"] is string dependent)
                        links.Add((antecedent, dependent));
                }
            }
            return links;
        }
    }
}
