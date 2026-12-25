using System;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Klocman.WindowsInstaller;

internal enum InstallState
{
    MoreData = -3,
    Unknown = -1,
    Absent = 2,
    Installed = 5
}

// Only published product metadata. Listing never opens an MSI database or walks components.
internal static partial class NativeMethods
{
    private const string Msi = "msi.dll";
    internal const int MoreData = 234;
    internal const int NoMoreItems = 259;

    [LibraryImport(Msi, EntryPoint = "MsiGetProductCodeW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetProductCode(string component, Span<char> product);

    [LibraryImport(Msi, EntryPoint = "MsiGetComponentPathExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetComponentPath(ReadOnlySpan<char> product, string component, nint user, int context,
        Span<char> path, ref int length);

    [LibraryImport(Msi, EntryPoint = "MsiEnumProductsW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int EnumProducts(int index, Span<char> product);

    [LibraryImport(Msi, EntryPoint = "MsiGetShortcutTargetW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetShortcutTarget(string shortcut, Span<char> product, nint feature, nint component);

    [LibraryImport(Msi, EntryPoint = "MsiQueryProductStateW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial InstallState QueryProductState(string product);

    [LibraryImport(Msi, EntryPoint = "MsiGetProductInfoW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetProductInfo(string product, string property, Span<char> value, ref int length);

    [LibraryImport(Msi, EntryPoint = "MsiGetFileSignatureInformationW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetSignature(string path, int flags, out nint certificate, nint hash, ref int hashLength);

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CertFreeCertificateContext(nint certificate);
}
