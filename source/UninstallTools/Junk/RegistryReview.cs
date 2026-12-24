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

namespace UninstallTools.Junk;

// Recheck the reviewed key or value immediately before removal. A shared key can
// legitimately change when another selected value in that same key is removed.
internal sealed record RegistryReview(uint Kind, object Data)
{
    private readonly record struct KeyStamp(string Name, uint Children, uint Values, long LastWriteTime);

    internal static RegistryReview? Capture(RegistryKeyJunk item)
    {
        using var key = item.OpenRegKey();
        if (key == null) return null;
        if (item is RegistryValueJunk value)
        {
            if (key.GetValue(value.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null) return null;
            var data = RegistryBackup.ReadValue(key, value.ValueName, out var kind);
            return new RegistryReview(kind, data);
        }

        // A change to a grandchild need not update the parent's timestamp.
        var stamps = new List<KeyStamp>();
        RegistryTree.Visit(key, node =>
        {
            var result = RegQueryInfoKeyW(node.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var children,
                IntPtr.Zero, IntPtr.Zero, out var values, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var written);
            if (result != 0)
                throw new IOException($"Cannot verify registry key {node.Name}.", new Win32Exception(result));
            stamps.Add(new KeyStamp(node.Name, children, values, written));
        });
        return new RegistryReview(uint.MaxValue, stamps.ToArray());
    }

    internal static void Validate(RegistryKeyJunk item, RegistryReview? reviewed)
    {
        var current = Capture(item);
        if (reviewed == null || current == null || reviewed.Kind != current.Kind ||
            !StructuralComparisons.StructuralEqualityComparer.Equals(reviewed.Data, current.Data))
            throw new IOException($"Registry cleanup target changed or cannot be verified: {item.GetDisplayName()}");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int RegQueryInfoKeyW(SafeRegistryHandle key, IntPtr className, IntPtr classSize,
        IntPtr reserved, out uint subKeys, IntPtr maxSubKey, IntPtr maxClass, out uint values,
        IntPtr maxValueName, IntPtr maxValue, IntPtr securityDescriptor, out long lastWriteTime);
}
