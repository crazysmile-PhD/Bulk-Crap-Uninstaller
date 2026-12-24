using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk.Finders.Registry
{
    public class HeapLeakDetectionScanner : IJunkCreator
    {
        private const string RegKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\RADAR\HeapLeakDetection\DiagnosedApplications";

        private readonly Func<string[]> _readNames;
        private Dictionary<string, string> _lookup;

        public HeapLeakDetectionScanner() : this(() =>
        {
            using var key = RegistryTools.OpenRegistryKey(RegKey);
            return key?.GetSubKeyNames();
        }) { }

        internal HeapLeakDetectionScanner(Func<string[]> readNames)
        {
            _readNames = readNames;
        }

        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers)
        {
            _lookup = _readNames()?.Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(name => name, StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
        {
            if (_lookup == null || target.SortedExecutables == null || target.SortedExecutables.Length == 0)
                return Enumerable.Empty<IJunkResult>();

            return target.SortedExecutables.Attempt(x =>
                {
                    _lookup.TryGetValue(Path.GetFileName(x), out var hit);
                    return hit;
                })
                .Where(x => x != null)
                .Select(x =>
                {
                    var junk = new RegistryKeyJunk(Path.Combine(RegKey, x), target, this);
                    junk.Confidence.Add(ConfidenceRecords.ExplicitConnection);
                    return junk;
                });
        }

        public string CategoryName => "HeapLeakDetection";
    }
}