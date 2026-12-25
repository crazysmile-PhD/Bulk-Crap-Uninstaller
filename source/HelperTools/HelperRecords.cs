using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Klocman;

// The command-line format is public. Only named fields belong on the wire.
internal interface IHelperRecord
{
    static abstract int FieldWidth { get; }
    void WriteFields(HelperRecordWriter writer);
}

internal sealed class HelperRecordWriter
{
    private readonly StringBuilder _buffer = new(512);
    private readonly int _width;

    private HelperRecordWriter(int width) => _width = width;

    internal static void WriteAll<T>(TextWriter output, IEnumerable<T> records) where T : IHelperRecord
    {
        var writer = new HelperRecordWriter(T.FieldWidth);
        foreach (var record in records)
        {
            writer._buffer.Clear();
            record.WriteFields(writer);
            // One blank line between records, including after the last one.
            output.WriteLine(writer._buffer);
        }
    }

    // Steam's single-app info command has a different, human-readable format.
    internal static void WriteDetails<T>(TextWriter output, T record) where T : IHelperRecord
    {
        var writer = new HelperRecordWriter(0);
        record.WriteFields(writer);
        output.Write(writer._buffer);
    }

    private StringBuilder StartField(string name)
    {
        _buffer.Append(name);
        return _width == 0 ? _buffer.Append(" - ") : _buffer.Append(':').Append(' ', _width + 2 - name.Length);
    }

    internal void Field(string name, int value)
    {
        StartField(name).Append(CultureInfo.InvariantCulture, $"{value}").AppendLine();
    }

    internal void Field(string name, bool? value) => Field(name, value?.ToString());

    internal void Field(string name, string? value)
    {
        StartField(name);
        // Never allow a manifest value to inject another field or record.
        var text = (value ?? (_width == 0 ? "N/A" : null)).AsSpan();
        int end;
        while ((end = text.IndexOfAny('\r', '\n')) >= 0)
        {
            _buffer.Append(text[..end]).Append(' ');
            var skip = text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1;
            text = text[(end + skip)..];
        }
        _buffer.Append(text).AppendLine();
    }
}

internal static class HelperRecordReader
{
    internal static IEnumerable<Dictionary<string, string>> Read(string output)
    {
        Dictionary<string, string>? fields = null;
        // Retain field names only for this query. Values and the line array need no temporary strings.
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var start = 0; start < output.Length;)
        {
            var end = output.IndexOf('\n', start, StringComparison.Ordinal);
            if (end < 0) end = output.Length;
            var length = end - start;
            if (length > 0 && output[end - 1] == '\r') length--;
            if (length == 0)
            {
                if (fields != null) yield return fields;
                fields = null;
            }
            else
            {
                // Keep malformed rows visible to the provider's validation. Reject duplicate keys.
                fields ??= new Dictionary<string, string>(7, StringComparer.Ordinal);
                AddField(fields, names, output.AsSpan(start, length));
            }
            start = end + 1;
        }
        if (fields != null) yield return fields;
    }

    private static void AddField(Dictionary<string, string> fields, HashSet<string> names, ReadOnlySpan<char> line)
    {
        var separator = line.IndexOf(':');
        if (separator < 0) return;
        var key = line[..separator].Trim();
        if (!names.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key, out var name))
        {
            name = key.ToString();
            names.Add(name);
        }
        fields.Add(name, line[(separator + 1)..].Trim().ToString());
    }
}
