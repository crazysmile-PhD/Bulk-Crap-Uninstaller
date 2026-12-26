#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Klocman.Tools;

public static class RegistryBackup
{
    public static void Export(string destination, IEnumerable<string?> paths, bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Write(destination, overwrite, writer =>
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (RegistryTools.StripKeyRoot(path).Length == 0)
                    throw new IOException("A registry backup must specify a subkey.");
                WriteTree(writer, path, seen);
            }
            if (seen.Count == 0) throw new IOException("No registry keys were selected.");
        });
    }

    public static void ExportValue(string destination, string path, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Write(destination, false, writer => WriteValue(writer, path, name));
    }

    // A null name exports the entire key. An empty name selects only its default value.
    internal static void ExportVerified(string destination, string path, string? valueName)
    {
        if (RegistryTools.StripKeyRoot(path).Length == 0)
            throw new IOException("A registry backup must specify a subkey.");
        Write(destination, false, writer =>
        {
            if (valueName == null) WriteTree(writer, path, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            else WriteValue(writer, path, valueName);
        }, verify: true);
    }

    private static void WriteTree(TextWriter writer, string path, HashSet<string> seen)
    {
        using var key = Open(path);
        RegistryTree.Visit(key, current =>
        {
            if (!seen.Add(current.Name)) return;
            Section(writer, current.Name);
            var names = current.GetValueNames();
            Array.Sort(names, StringComparer.Ordinal);
            foreach (var name in names) Value(writer, current, name);
        });
    }

    private static void WriteValue(TextWriter writer, string path, string name)
    {
        using var key = Open(path);
        Section(writer, key.Name);
        Value(writer, key, name);
    }

    private static RegistryKey Open(string path) =>
        RegistryTools.OpenRegistryKey(path) ?? throw new IOException($"Cannot back up missing registry key {path}.");

    private static void Write(string destination, bool overwrite, Action<TextWriter> export, bool verify = false)
    {
        var path = Path.GetFullPath(destination);
        var temporary = Path.Combine(Path.GetDirectoryName(path) ?? throw new IOException(), Path.GetRandomFileName());
        using var file = new FileStream(temporary, FileMode.CreateNew, verify ? FileAccess.ReadWrite : FileAccess.Write, FileShare.None);
        try
        {
            Format(file);
            if (verify)
            {
                // Flush to disk and compare to an independent, fresh registry read
                // while the staging file is still exclusively held.
                file.Flush(flushToDisk: true);
                file.Position = 0;
                var actual = SHA256.HashData(file);
                using var expected = SHA256.Create();
                using var digest = new CryptoStream(Stream.Null, expected, CryptoStreamMode.Write);
                Format(digest);
                digest.FlushFinalBlock();
                if (!actual.AsSpan().SequenceEqual(expected.Hash))
                    throw new IOException("Registry backup differs from the current registry contents.");
            }
            file.Close();
            File.Move(temporary, path, overwrite);
        }
        catch
        {
            file.Close();
            File.Delete(temporary);
            throw;
        }

        void Format(Stream output)
        {
            using var writer = new StreamWriter(output, Encoding.Unicode, leaveOpen: true);
            writer.WriteLine("Windows Registry Editor Version 5.00");
            export(writer);
        }
    }

    private static void Section(TextWriter writer, string name)
    {
        CheckName(name);
        writer.WriteLine();
        writer.WriteLine($"[{name}]");
    }

    private static void CheckName(string name)
    {
        if (name.AsSpan().ContainsAny('\r', '\n', '\0'))
            throw new IOException("A registry name cannot be represented safely in a .reg file.");
    }

    private static void Value(TextWriter writer, RegistryKey key, string name)
    {
        CheckName(name);
        var label = name.Length == 0 ? "@" : "\"" + Escape(name) + "\"";
        var data = ReadValue(key, name, out var type);
        writer.Write(label);
        writer.Write('=');
        if (type == 1 && data.Length >= 2 && data.Length % 2 == 0 && data[^2] == 0 && data[^1] == 0)
        {
            var text = Encoding.Unicode.GetString(data.AsSpan(0, data.Length - 2));
            if (!text.AsSpan().ContainsAny('\0', '\n', '\r') && text.AsSpan().IndexOf('\uFFFD') < 0)
            {
                writer.WriteLine($"\"{Escape(text)}\"");
                return;
            }
        }
        if (type == 4 && data.Length == 4)
        {
            writer.WriteLine(FormattableString.Invariant($"dword:{BinaryPrimitives.ReadUInt32LittleEndian(data):x8}"));
            return;
        }

        writer.Write(type == 3 ? "hex:" : FormattableString.Invariant($"hex({type:x}):"));
        const string hex = "0123456789abcdef";
        for (var i = 0; i < data.Length; i++)
        {
            if (i != 0) writer.Write(i % 24 == 0 ? ",\\\r\n  " : ",");
            writer.Write(hex[data[i] >> 4]);
            writer.Write(hex[data[i] & 15]);
        }
        writer.WriteLine();
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    internal static byte[] ReadValue(RegistryKey key, string name, out uint type)
    {
        uint size = 0;
        Check(RegQueryValueExW(key.Handle, name, IntPtr.Zero, out type, null, ref size));
        if (size > 16 * 1024 * 1024) throw new IOException("Registry value exceeds the backup limit.");
        var data = new byte[size];
        Check(RegQueryValueExW(key.Handle, name, IntPtr.Zero, out type, data, ref size));
        if (size != data.Length) throw new IOException($"Registry value changed: {key.Name}");
        return data;
    }

    private static void Check(int result)
    {
        if (result != 0) throw new IOException("Failed to read registry value.", new Win32Exception(result));
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegQueryValueExW(SafeRegistryHandle key, string name, IntPtr reserved,
        out uint type, [Out] byte[]? data, ref uint size);
}
