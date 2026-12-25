using System;
using Microsoft.Win32;

namespace BulkCrapUninstallerTests;

internal sealed class ReinstalledProduct
{
    private const string Parent = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private readonly string _name = $"BCU.Test.{Guid.NewGuid():N}";
    internal string FullName => $@"HKEY_CURRENT_USER\{Parent}\{_name}";

    internal void Register()
    {
        using var parent = Registry.CurrentUser.CreateSubKey(Parent);
        using var registration = parent.CreateSubKey(_name, true, RegistryOptions.Volatile);
    }

    internal void Cleanup() => Registry.CurrentUser.DeleteSubKey(Parent + "\\" + _name, false);
}
