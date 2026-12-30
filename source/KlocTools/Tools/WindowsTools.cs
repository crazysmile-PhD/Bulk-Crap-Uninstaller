#nullable enable
using System;
using System.Collections.Frozen;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;

namespace Klocman.Tools;

internal static class WindowsTools
{
    private static readonly FrozenSet<string> ExecutableExtensions = new string[]
    {
        ".0xe", ".73k", ".89k", ".a6p", ".ac", ".acc", ".acr", ".actm", ".ahk", ".air",
        ".app", ".arscript", ".as", ".asb", ".awk", ".azw2", ".bat", ".beam", ".bin", ".btm",
        ".cel", ".celx", ".chm", ".cmd", ".cof", ".com", ".cpl", ".crt", ".dek", ".dld",
        ".dmc", ".docm", ".dotm", ".dxl", ".ear", ".ebm", ".ebs", ".ebs2", ".ecf", ".eham",
        ".elf", ".es", ".ex4", ".exe", ".exopc", ".ezs", ".fas", ".fky", ".fpi", ".frs",
        ".fxp", ".gadget", ".gs", ".ham", ".hms", ".hpf", ".hta", ".iim", ".inf1", ".ins",
        ".inx", ".ipf", ".isp", ".isu", ".jar", ".job", ".js", ".jse", ".jsx", ".kix",
        ".lnk", ".lo", ".ls", ".mam", ".mcr", ".mel", ".mpx", ".mrc", ".ms", ".msc",
        ".msi", ".msp", ".mst", ".mxe", ".nexe", ".obs", ".ore", ".otm", ".paf", ".pex",
        ".pif", ".plx", ".potm", ".ppam", ".ppsm", ".pptm", ".prc", ".ps1", ".pvd", ".pwc",
        ".pyc", ".pyo", ".qpx", ".rbx", ".reg", ".rgs", ".rox", ".rpj", ".s2a", ".sbs",
        ".sca", ".scar", ".scb", ".scr", ".script", ".sct", ".shb", ".shs", ".smm", ".spr",
        ".tcp", ".thm", ".tlb", ".tms", ".u3p", ".udf", ".upx", ".url", ".vb", ".vbe",
        ".vbs", ".vbscript", ".vlx", ".vpm", ".wcm", ".widget", ".wiz", ".wpk", ".wpm", ".ws",
        ".wsf", ".xap", ".xbap", ".xlam", ".xlm", ".xlsm", ".xltm", ".xqt", ".xys", ".zl9",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    internal static bool HasExecutableExtension(ReadOnlySpan<char> filename, bool includeLibraries = false)
    {
        var extension = Path.GetExtension(filename);
        if (extension.IsEmpty) return false;
        return ExecutableExtensions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(extension) ||
               includeLibraries && (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                                    extension.Equals(".sys", StringComparison.OrdinalIgnoreCase));
    }

    internal static void OpenExplorerFocusedOnObject(string objectPath) =>
        Process.Start(WindowsCommands.ShowInExplorer(objectPath))?.Dispose();

    internal static string ResolveShortcut(string filename) => ReadShortcut(filename, false).Command;
    internal static string ResolveShortcutCommand(string filename) => ReadShortcut(filename, true).Command;

    internal static (string Command, string WorkingDirectory) ReadStartupShortcut(string filename) =>
        ReadShortcut(filename, true, readWorkingDirectory: true);

    private static (string Command, string WorkingDirectory) ReadShortcut(string filename, bool includeArguments,
        bool readWorkingDirectory = false)
    {
        var link = new ShellLink();
        try
        {
            ((IPersistFile)link).Load(filename, 0);
            var shell = (IShellLinkW)link;
            const int maxCharacters = 32768;
            var buffer = new StringBuilder(maxCharacters);
            shell.GetPath(buffer, maxCharacters, IntPtr.Zero, 0);
            if (buffer.Length >= maxCharacters - 1)
                throw new PathTooLongException();
            var target = buffer.ToString();
            if (!includeArguments || target.Length == 0) return (target, string.Empty);
            buffer.Clear();
            shell.GetArguments(buffer, maxCharacters);
            if (buffer.Length >= maxCharacters - 1)
                throw new InvalidDataException("Truncated shortcut arguments.");
            var command = new ProcessStartCommand(target, buffer.ToString()).ToString();
            if (!readWorkingDirectory) return (command, string.Empty);
            buffer.Clear();
            shell.GetWorkingDirectory(buffer, maxCharacters);
            if (buffer.Length >= maxCharacters - 1)
                throw new InvalidDataException("Truncated shortcut working directory.");
            return (command, buffer.ToString());
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int capacity, IntPtr findData, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int capacity);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int capacity);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int capacity);
    }

    internal static void FlashTaskbar(Form form)
    {
        if (form.ContainsFocus) return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(), Handle = form.Handle,
            Flags = 2,
            Count = 3
        };
        FlashWindowEx(ref info);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        internal uint Size;
        internal IntPtr Handle;
        internal uint Flags;
        internal uint Count;
        internal uint Timeout;
    }
}
