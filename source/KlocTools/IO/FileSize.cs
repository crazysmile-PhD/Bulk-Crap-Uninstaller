/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;
using Klocman.Properties;

namespace Klocman.IO;

public record struct FileSize(long Kilobytes) : IXmlSerializable, IComparable<FileSize>, IComparable
{
    private const long Megabyte = 1024;
    private const long Gigabyte = Megabyte * 1024;
    private const long Terabyte = Gigabyte * 1024;

    public static readonly FileSize Empty;
    public long Kilobytes { get; private set; } = Math.Max(0, Kilobytes);

    public static FileSize FromBytes(long bytes) => new(bytes / 1024);
    public static FileSize FromKilobytes(long kilobytes) => new(kilobytes);

    public static FileSize SumFileSizes(IEnumerable<FileSize> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        long total = 0;
        foreach (var size in sizes)
        {
            // Registry estimates are supplied by third parties and may contain absurd values.
            if (long.MaxValue - total < size.Kilobytes) return new(long.MaxValue);
            total += size.Kilobytes;
        }
        return new(total);
    }

    public readonly int CompareTo(FileSize other) => Kilobytes.CompareTo(other.Kilobytes);
    public readonly int CompareTo(object? obj) => obj switch
    {
        null => 1,
        FileSize size => CompareTo(size),
        _ => throw new ArgumentException("Expected a file size.", nameof(obj))
    };

    public static bool operator <(FileSize left, FileSize right) => left.Kilobytes < right.Kilobytes;
    public static bool operator >(FileSize left, FileSize right) => left.Kilobytes > right.Kilobytes;
    public static bool operator <=(FileSize left, FileSize right) => left.Kilobytes <= right.Kilobytes;
    public static bool operator >=(FileSize left, FileSize right) => left.Kilobytes >= right.Kilobytes;

    public readonly long GetKbSize(bool treatEmptyAsLargest = false) =>
        treatEmptyAsLargest && Kilobytes == 0 ? long.MaxValue : Kilobytes;

    // The list groups rows by this exact unit. Keep the display and the group label in sync.
    public readonly long UnitKilobytes => Kilobytes switch
    {
        >= Terabyte => Terabyte,
        >= Gigabyte => Gigabyte,
        >= Megabyte => Megabyte,
        > 0 => 1,
        _ => 0
    };

    public static string GetUnitName(long kilobytes) => new FileSize(kilobytes).UnitKilobytes switch
    {
        Terabyte => Localisation.FileSize_TB_Long,
        Gigabyte => Localisation.FileSize_GB_Long,
        Megabyte => Localisation.FileSize_MB_Long,
        1 => Localisation.FileSize_KB_Long,
        _ => string.Empty
    };

    public override readonly string ToString()
    {
        var unit = UnitKilobytes;
        if (unit == 0) return string.Empty;
        var label = unit switch
        {
            Terabyte => Localisation.FileSize_TB_Short,
            Gigabyte => Localisation.FileSize_GB_Short,
            Megabyte => Localisation.FileSize_MB_Short,
            _ => Localisation.FileSize_KB_Short
        };
        return string.Create(CultureInfo.CurrentCulture, $"{(double)Kilobytes / unit:0.##} {label}");
    }

    public readonly XmlSchema? GetSchema() => null;

    public void ReadXml(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        reader.MoveToContent();
        if (reader.IsEmptyElement)
        {
            Kilobytes = 0;
            reader.Skip();
        }
        else
            Kilobytes = Math.Max(0, reader.ReadElementContentAsLong());
    }

    public readonly void WriteXml(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteValue(Kilobytes);
    }
}
