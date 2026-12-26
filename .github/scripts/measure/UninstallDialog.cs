using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Only used inside a disposable runner. Read the vendor uninstaller's visible
// controls without sending keystrokes to a foreground or unrelated window.
public static class UninstallDialog
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetLongPathName(string input, StringBuilder output, uint capacity);
    public static string FullPath(string input)
    {
        var buffer = new StringBuilder(32768);
        uint n = GetLongPathName(input, buffer, (uint)buffer.Capacity);
        return n > 0 && n < buffer.Capacity ? buffer.ToString() : "";
    }
    private delegate bool Visitor(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32")] private static extern bool EnumWindows(Visitor callback, IntPtr value);
    [DllImport("user32")] private static extern bool EnumChildWindows(IntPtr parent, Visitor callback, IntPtr value);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder value, int max);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint id, IntPtr wparam, StringBuilder text, uint flags, uint ms, out IntPtr result);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern bool PostMessage(IntPtr hwnd, uint id, IntPtr wparam, IntPtr lparam);
    [DllImport("user32")] private static extern int GetWindowLongW(IntPtr hwnd, int index);

    public sealed class Element
    {
        public long Handle;
        public int Pid;
        public string Class;
        public string Text;
        public bool Button;
        public bool Default;
        public bool Enabled;
        public bool TopLevel;
    }

    private static Element Read(IntPtr handle)
    {
        GetWindowThreadProcessId(handle, out int pid);
        var kind = new StringBuilder(100);
        GetClassName(handle, kind, kind.Capacity);
        var text = new StringBuilder(512);
        SendMessageTimeout(handle, 13, (IntPtr)text.Capacity, text, 2, 250, out _);
        var type = GetWindowLongW(handle, -16) & 15;
        var isButton = kind.ToString().EndsWith("Button", StringComparison.OrdinalIgnoreCase)
                        && (type == 0 || type == 1 || type == 14 || type == 15);
        return new Element { Handle=handle.ToInt64(), Pid=pid, Class=kind.ToString(),
            Text=text.ToString(), Button=isButton, Enabled=IsWindowEnabled(handle),
            Default=isButton && (type==1 || type==15) };
    }

    public static List<Element> Visible(int[] processes)
    {
        var allowed = new HashSet<int>(processes);
        var controls = new List<Element>();
        EnumWindows((parent,unused) => {
            GetWindowThreadProcessId(parent, out int pid);
            if (!allowed.Contains(pid) || !IsWindowVisible(parent) || !IsWindowEnabled(parent)) return true;
            var element=Read(parent);
            element.TopLevel=true;
            controls.Add(element);
            EnumChildWindows(parent, (child,unused2) => {
                GetWindowThreadProcessId(child, out int owner);
                if (owner == pid && IsWindowVisible(child)) controls.Add(Read(child));
                return true;
            }, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return controls;
    }

    public static bool Close(Element expected)
    {
        var handle = new IntPtr(expected.Handle);
        GetWindowThreadProcessId(handle, out int pid);
        return expected.TopLevel && pid == expected.Pid && IsWindowVisible(handle) &&
            IsWindowEnabled(handle) && PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
    }

    public static bool Click(Element expected)
    {
        var handle = new IntPtr(expected.Handle);
        var actual = Read(handle);
        return actual.Button && actual.Enabled && IsWindowVisible(handle) && actual.Pid == expected.Pid &&
            actual.Text == expected.Text && PostMessage(handle, 0x00F5, IntPtr.Zero, IntPtr.Zero);
    }
}
