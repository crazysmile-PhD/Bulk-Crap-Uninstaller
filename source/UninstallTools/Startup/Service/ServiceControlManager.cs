#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UninstallTools.Startup.Service;

// Native values from winsvc.h. Driver and per-user template types are not app services.
internal enum ServiceHost { Own = 0x10, Shared = 0x20 }
internal enum StartMode { Automatic = 2, Manual = 3, Disabled = 4 }

// Enumerate once and reuse the configuration buffer across service handles.
// The service database is authoritative, including changes not yet reflected in WMI.
internal static class ServiceControlManager
{
    private const int Connect = 1, Enumerate = 4;
    private const int QueryConfig = 1, ChangeConfig = 2, QueryStatus = 4, DeleteAccess = 0x10000;
    private const int Missing = 1060, MarkedForDelete = 1072, AccessDenied = 5;
    private const int ConfigBytes = 8192; // QueryServiceConfigW maximum.

    internal static List<ServiceRegistration> ReadApplications(string windows)
    {
        const int win32 = 0x30, allStates = 3, moreData = 234, pageBytes = 256 * 1024;
        using var manager = OpenSCManagerW(null, null, Connect | Enumerate);
        if (manager.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());

        var rows = new List<ServiceRegistration>();
        var size = Marshal.SizeOf<StatusRow>();
        var page = Marshal.AllocHGlobal(pageBytes + ConfigBytes);
        try
        {
            var resume = 0;
            while (true)
            {
                var previous = resume;
                var done = EnumServicesStatusExW(manager, 0, win32, allStates, page, pageBytes, out _,
                    out var count, ref resume, null);
                var error = Marshal.GetLastPInvokeError();
                if (!done && (error != moreData || previous == resume)) throw new Win32Exception(error);
                for (var i = 0; i < count; i++)
                {
                    var row = Marshal.PtrToStructure<StatusRow>(page + i * size);
                    if (row.Status.Type is not (ServiceHost.Own or ServiceHost.Shared)) continue;
                    var name = Text(row.Name);
                    using var handle = OpenServiceW(manager, name, QueryConfig);
                    if (handle.IsInvalid)
                    {
                        var code = Marshal.GetLastPInvokeError();
                        if (code is AccessDenied or Missing or MarkedForDelete) continue;
                        throw new Win32Exception(code);
                    }
                    try
                    {
                        var config = Read(handle, name, page + pageBytes);
                        if (ServiceEntryFactory.IsApplicationService(config.Type, config.Command, windows))
                            rows.Add(config);
                    }
                    catch (Win32Exception ex) when (ex.NativeErrorCode is AccessDenied or Missing or MarkedForDelete) { }
                }
                if (done) return rows;
            }
        }
        finally { Marshal.FreeHGlobal(page); }
    }

    private static string Text(IntPtr pointer) => Marshal.PtrToStringUni(pointer) ?? string.Empty;

    private static ServiceRegistration Read(Handle service, string name, IntPtr buffer)
    {
        if (!QueryServiceConfigW(service, buffer, ConfigBytes, out _))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        var config = Marshal.PtrToStructure<Configuration>(buffer);
        return new ServiceRegistration(name, Text(config.DisplayName), config.Type, Text(config.Binary),
            config.Start, Text(config.Account));
    }

    // Never open a service by name again between comparing the reviewed configuration and
    // the action. Only request mutation rights for that one user-approved operation.
    private static void WithReviewed(ServiceRegistration expected, int rights, Action<Handle>? action)
    {
        using var manager = OpenSCManagerW(null, null, Connect);
        if (manager.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        using var service = OpenServiceW(manager, expected.Name, QueryConfig | rights);
        if (service.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        var buffer = Marshal.AllocHGlobal(ConfigBytes);
        try { expected.Verify(Read(service, expected.Name, buffer)); }
        finally { Marshal.FreeHGlobal(buffer); }
        action?.Invoke(service);
    }

    internal static bool Matches(ServiceRegistration expected)
    {
        try
        {
            WithReviewed(expected, 0, null);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is Missing or MarkedForDelete or AccessDenied) { return false; }
        catch (IOException) { return false; }
    }

    internal static ServiceRegistration SetAutomatic(ServiceRegistration expected, bool enabled)
    {
        var start = enabled ? StartMode.Automatic : StartMode.Disabled;
        WithReviewed(expected, ChangeConfig, service =>
        {
            const int unchanged = -1;
            if (!ChangeServiceConfigW(service, unchanged, start, unchanged, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        });
        return expected with { Start = start };
    }

    internal static void Delete(ServiceRegistration expected) =>
        WithReviewed(expected, DeleteAccess | QueryStatus, service =>
        {
            if (!QueryServiceStatus(service, out var status)) throw new Win32Exception(Marshal.GetLastPInvokeError());
            const int stopped = 1;
            if (status.State != stopped || status.Type != ServiceHost.Own)
                throw new IOException($"The service is running or shared: {expected.Name}");
            if (!DeleteService(service)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        });

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        internal ServiceHost Type;
        internal int State;
        internal int Accepted, ExitCode, ServiceExitCode, Checkpoint, WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StatusRow
    {
        internal IntPtr Name, DisplayName;
        internal ServiceStatus Status;
        internal int ProcessId, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Configuration
    {
        internal ServiceHost Type;
        internal StartMode Start;
        internal int ErrorControl;
        internal IntPtr Binary, Group;
        internal int Tag;
        internal IntPtr Dependencies, Account, DisplayName;
    }

    private sealed class Handle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern Handle OpenSCManagerW(string? machine, string? database, int access);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern Handle OpenServiceW(Handle manager, string name, int access);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumServicesStatusExW(Handle manager, int level, int type, int state,
        IntPtr buffer, int size, out int needed, out int count, ref int resume, string? group);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceConfigW(Handle service, IntPtr buffer, int size, out int needed);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatus(Handle service, out ServiceStatus status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeServiceConfigW(Handle service, int type, StartMode start, int errorControl,
        IntPtr binary, IntPtr group, IntPtr tag, IntPtr dependencies, IntPtr account, IntPtr password, IntPtr displayName);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteService(Handle service);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr handle);
}
