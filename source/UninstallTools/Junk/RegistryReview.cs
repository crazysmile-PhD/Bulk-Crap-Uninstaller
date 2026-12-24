using System;
using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

// Recheck the reviewed key or value immediately before removal. A shared key can
// legitimately change when another selected value in that same key is removed.
internal sealed record RegistryReview(RegistryValueKind Kind, object Data)
{
    internal static RegistryReview Capture(RegistryKeyJunk item)
    {
        using var key = item.OpenRegKey();
        if (key == null) return null;
        if (item is RegistryValueJunk value)
        {
            var data = key.GetValue(value.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return data == null ? null : new RegistryReview(key.GetValueKind(value.ValueName), data);
        }

        var result = RegQueryInfoKeyW(key.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var children,
            IntPtr.Zero, IntPtr.Zero, out var values, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var written);
        if (result != 0)
            throw new IOException($"Cannot verify registry key {item.FullRegKeyPath}.", new Win32Exception(result));
        return new RegistryReview(RegistryValueKind.Unknown, (children, values, written));
    }

    internal static void Validate(RegistryKeyJunk item, RegistryReview reviewed)
    {
        var current = Capture(item);
        if (reviewed == null || current == null || reviewed.Kind != current.Kind ||
            !StructuralComparisons.StructuralEqualityComparer.Equals(reviewed.Data, current.Data))
            throw new IOException($"Registry cleanup target changed or cannot be verified: {item.GetDisplayName()}");
    }

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int RegQueryInfoKeyW(SafeRegistryHandle key, IntPtr className, IntPtr classSize,
        IntPtr reserved, out uint subKeys, IntPtr maxSubKey, IntPtr maxClass, out uint values,
        IntPtr maxValueName, IntPtr maxValue, IntPtr securityDescriptor, out long lastWriteTime);
}
