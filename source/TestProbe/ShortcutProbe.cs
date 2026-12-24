using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using UninstallTools;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Misc;

namespace BulkCrapUninstallerTests;

// The fixture is never launched and lives outside the start menu and desktop.
internal static class ShortcutProbe
{
    internal static void Verify(DirectoryInfo root)
    {
        var location = root.CreateSubdirectory("Example Editor");
        var exe = Path.Combine(location.FullName, "Editor.exe");
        var path = Path.Combine(root.FullName, "Editor.lnk");
        File.WriteAllText(exe, "fixture");
        Write(path, exe, "");
        var link = ShortcutTarget.Read(path) ?? throw new InvalidDataException("Failed to read an application shortcut.");
        var scanner = new ShortcutJunk();
        scanner.Add(link);
        var app = new ApplicationUninstallerEntry { InstallLocation = location.FullName, DisplayName = "Editor" };
        var row = (FileSystemJunk)scanner.FindJunk(app).Single();
        link.Verify(row);
        Write(path, exe, "--profile=another");
        if (ShortcutTarget.Read(path) != null) throw new InvalidDataException("A profile link was offered for cleanup.");
        try { link.Verify(row); }
        catch (IOException) { return; }
        throw new InvalidDataException("A changed shortcut was accepted for cleanup.");
    }

    private static void Write(string path, string exe, string arguments)
    {
        var link = new ShellLink();
        try
        {
            var writer = (IShellLinkW)link;
            writer.SetPath(exe);
            writer.SetArguments(arguments);
            ((IPersistFile)link).Save(path, true);
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void _VtblGap1_8(); // GetPath through GetArguments
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void _VtblGap2_8(); // GetHotkey through Resolve
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
