using System;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Klocman.WindowsInstaller;

internal enum InstallState
{
    MoreData = -3,
    Unknown = -1,
    Broken = 0,
    Absent = 2,
    Local = 3,
    Installed = 5
}

// All strings, capacities and returned lengths are UTF-16 characters. MSIHANDLE is a
// 32-bit integer even on 64-bit systems. The only database mode used here is read-only.
internal static partial class NativeMethods
{
    private const string Msi = "msi.dll";
    internal const int MoreData = 234;
    internal const int NoMoreItems = 259;

    [LibraryImport(Msi, EntryPoint = "MsiEnumProductsW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int EnumProducts(int index, Span<char> product);

    [LibraryImport(Msi, EntryPoint = "MsiQueryProductStateW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial InstallState QueryProductState(string product);

    [LibraryImport(Msi, EntryPoint = "MsiGetProductInfoW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetProductInfo(string product, string property, Span<char> value, ref int length);

    [LibraryImport(Msi, EntryPoint = "MsiGetComponentPathExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial InstallState GetComponentPath(string product, string component, nint userSid,
        int context, Span<char> value, ref int length);

    [LibraryImport(Msi, EntryPoint = "MsiGetFileSignatureInformationW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetSignature(string path, int flags, out nint certificate, nint hash, ref int hashLength);

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CertFreeCertificateContext(nint certificate);

    [LibraryImport(Msi, EntryPoint = "MsiOpenDatabaseW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int OpenDatabase(string path, nint mode, out uint database);

    [LibraryImport(Msi, EntryPoint = "MsiDatabaseOpenViewW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int OpenView(uint database, string query, out uint view);

    [LibraryImport(Msi, EntryPoint = "MsiViewExecute")]
    internal static partial int ExecuteView(uint view, uint record);

    [LibraryImport(Msi, EntryPoint = "MsiViewFetch")]
    internal static partial int Fetch(uint view, out uint record);

    [LibraryImport(Msi, EntryPoint = "MsiRecordGetInteger")]
    internal static partial int GetInteger(uint record, uint field);

    [LibraryImport(Msi, EntryPoint = "MsiRecordGetStringW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetString(uint record, uint field, Span<char> buffer, ref int length);

    [LibraryImport(Msi, EntryPoint = "MsiCloseHandle")]
    internal static partial int CloseHandle(uint handle);
}
