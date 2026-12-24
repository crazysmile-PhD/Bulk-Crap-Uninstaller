#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace UninstallTools.Startup.Task;

internal sealed record TaskRegistration(string Name, string Xml, bool Enabled)
{
    // The inventory is deliberately limited to visible, top-level application tasks.
    // Never pass a path, an alias or an XML-supplied task name to a mutation.
    internal static bool IsRootTask(string name, string path) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") &&
        !name.AsSpan().ContainsAny('\\', '/', '\0') &&
        string.Equals(path, "\\" + name, StringComparison.Ordinal);

    internal void Verify(TaskRegistration current)
    {
        if (this != current) throw new IOException($"The scheduled task changed: {Name}");
    }
}

// Only the built-in local Task Scheduler is used. No scheduled task is created,
// launched or re-registered. Do not retain COM objects in list rows or across threads.
internal static class ScheduledTasks
{
    internal static List<TaskRegistration> Read() => WithRoot(folder =>
    {
        using var tasks = Own(folder.GetTasks(0));
        var count = tasks.Value.Count;
        var rows = new List<TaskRegistration>(count);
        for (var index = 1; index <= count; index++)
        {
            try
            {
                using var item = Own(tasks.Value.GetItem(index));
                rows.Add(Snapshot(item.Value));
            }
            catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException)
            {
                // A task can disappear during enumeration. Inaccessible tasks have no actions.
                System.Diagnostics.Trace.WriteLine(ex);
            }
        }
        return rows;
    });

    internal static bool Matches(TaskRegistration registration)
    {
        try
        {
            return WithRoot(folder =>
            {
                using var item = Own(folder.GetTask(registration.Name));
                return Snapshot(item.Value) == registration;
            });
        }
        catch (FileNotFoundException) { return false; }
    }

    internal static TaskRegistration SetEnabled(TaskRegistration registration, bool enabled) => WithRoot(folder =>
    {
        using var item = Own(folder.GetTask(registration.Name));
        registration.Verify(Snapshot(item.Value));
        item.Value.Enabled = enabled;
        return Snapshot(item.Value);
    });

    internal static void Delete(TaskRegistration registration) => WithRoot(folder =>
    {
        using var item = Own(folder.GetTask(registration.Name));
        registration.Verify(Snapshot(item.Value));
        folder.DeleteTask(registration.Name, 0);
        return true;
    });

    private static TaskRegistration Snapshot(IRegisteredTask item)
    {
        var name = item.Name;
        if (!TaskRegistration.IsRootTask(name, item.Path)) throw new InvalidDataException("Unexpected scheduled task path.");
        return new TaskRegistration(name, item.Xml, item.Enabled);
    }

    private static TResult WithRoot<TResult>(Func<ITaskFolder, TResult> action)
    {
        using var service = Own((ITaskService)new Scheduler());
        service.Value.Connect(null, null, null, null);
        using var folder = Own(service.Value.GetFolder("\\"));
        return action(folder.Value);
    }

    private static Reference<T> Own<T>(T value) where T : class => new(value);

    private readonly record struct Reference<T>(T Value) : IDisposable where T : class
    {
        public void Dispose() => Marshal.ReleaseComObject(Value);
    }

    // Local projection of the dual interfaces in the Windows SDK's taskschd.h.
    // Interop gaps preserve the SDK's method slots without exposing unused operations.
    [ComImport, Guid("0f87369f-a4e5-4cfc-bd3e-73e6154572dd")]
    private class Scheduler { }

    [ComImport, Guid("2faba4c7-4da9-4013-9697-20cc3fd40f85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface ITaskService
    {
        ITaskFolder GetFolder(string path);
        void _VtblGap1_2(); // GetRunningTasks, NewTask
        void Connect(object? server, object? user, object? domain, object? password);
    }

    [ComImport, Guid("8cfac062-a080-4c15-9a88-aa7c2af80dfc"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface ITaskFolder
    {
        void _VtblGap1_6(); // Name through DeleteFolder
        IRegisteredTask GetTask(string path);
        IRegisteredTaskCollection GetTasks(int flags);
        void DeleteTask(string name, int flags);
    }

    [ComImport, Guid("86627eb4-42a7-41e4-a4d9-ac33a72f2d52"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IRegisteredTaskCollection
    {
        int Count { get; }
        IRegisteredTask GetItem(object index);
    }

    [ComImport, Guid("9c86f320-dee3-4dd1-b972-a303f26b061e"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IRegisteredTask
    {
        string Name { get; }
        string Path { get; }
        int State { get; }
        bool Enabled
        {
            [return: MarshalAs(UnmanagedType.VariantBool)] get;
            [param: MarshalAs(UnmanagedType.VariantBool)] set;
        }
        void _VtblGap1_8(); // Run through Definition
        string Xml { get; }
    }
}
