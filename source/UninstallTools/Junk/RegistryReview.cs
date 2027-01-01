#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Klocman.Tools;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

namespace UninstallTools.Junk;

internal sealed record RegistryReview(uint Kind, object Data)
{
    private readonly record struct KeyStamp(string Name, uint Children, uint Values, long LastWriteTime);

    internal static RegistryReview? Capture(RegistryKeyJunk item)
    {
        using var key = item.OpenRegKey();
        if (key == null && item is SoftwareRegKeyScanner.ScoredKey)
            throw new IOException($"Registry key disappeared during review: {item.FullRegKeyPath}");
        if (key == null) return null;
        if (item is RegistryValueJunk value)
        {
            if (key.GetValue(value.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null) return null;
            var data = RegistryBackup.ReadValue(key, value.ValueName, out var kind);
            return new RegistryReview(kind, data);
        }

        var stamps = new List<KeyStamp>();
        HashSet<SoftwareRegKeyScanner.Location>? evidence = item is SoftwareRegKeyScanner.ScoredKey ? [] : null;
        RegistryTree.Visit(key, node =>
        {
            var result = RegQueryInfoKeyW(node.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var children,
                IntPtr.Zero, IntPtr.Zero, out var values, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var written);
            if (result != 0)
                throw new IOException($"Cannot verify registry key {node.Name}.", new Win32Exception(result));
            stamps.Add(new KeyStamp(node.Name, children, values, written));
            evidence?.UnionWith(SoftwareRegKeyScanner.ReadLocations(node));
        });
        if (item is SoftwareRegKeyScanner.ScoredKey scored && !scored.Matches(evidence!))
            throw new IOException($"Registry locations changed during review: {item.FullRegKeyPath}");
        return new RegistryReview(uint.MaxValue, stamps.ToArray());
    }

    internal bool Matches(RegistryReview? other) =>
        other != null && Kind == other.Kind && StructuralComparisons.StructuralEqualityComparer.Equals(Data, other.Data);

    internal static void Validate(RegistryKeyJunk item, RegistryReview? reviewed)
    {
        var current = Capture(item);
        if (reviewed?.Matches(current) != true)
            throw new IOException($"Registry cleanup target changed or cannot be verified: {item.GetDisplayName()}");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int RegQueryInfoKeyW(SafeRegistryHandle key, IntPtr className, IntPtr classSize,
        IntPtr reserved, out uint subKeys, IntPtr maxSubKey, IntPtr maxClass, out uint values,
        IntPtr maxValueName, IntPtr maxValue, IntPtr securityDescriptor, out long lastWriteTime);
}
