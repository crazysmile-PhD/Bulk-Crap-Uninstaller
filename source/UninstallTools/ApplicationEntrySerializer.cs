/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Serialization;
using Klocman;
using Klocman.Tools;

namespace UninstallTools;

public sealed class ApplicationEntrySerializer
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
    private static readonly JsonWriterOptions JsonOptions = new() { Indented = true };

    public Collection<ApplicationUninstallerEntry> Items { get; } = [];

    public ApplicationEntrySerializer() { }

    private ApplicationEntrySerializer(IEnumerable<ApplicationUninstallerEntry> entries) =>
        Items = new Collection<ApplicationUninstallerEntry>(entries.ToList());

    public static void SerializeApplicationEntries(string filename, IEnumerable<ApplicationUninstallerEntry> items) =>
        LocalFile.Replace(filename, stream => WriteXml(stream, items));

    public static void WriteXml(Stream output, IEnumerable<ApplicationUninstallerEntry> items)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(items);
        using var writer = new StreamWriter(output, Utf8NoBom, leaveOpen: true);
        WriteXml(writer, items);
    }

    public static string SerializeApplicationEntriesToXml(IEnumerable<ApplicationUninstallerEntry> items)
    {
        using var output = new Utf8StringWriter();
        WriteXml(output, items);
        return output.ToString();
    }

    // Filter only the text actually written to XML. Export must never write values
    // back through the application's setters or copy private handles and caches.
    private sealed class CleanTextWriter(TextWriter output) : XmlTextWriter(output)
    {
        public override void WriteString(string? text) => base.WriteString(SerializationTools.SanitizeInvalidXmlCharacters(text));
    }

    private sealed class Utf8StringWriter() : StringWriter(CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => Utf8NoBom;
    }

    private static void WriteXml(TextWriter output, IEnumerable<ApplicationUninstallerEntry> entries)
    {
        using var writer = new CleanTextWriter(output) { Formatting = Formatting.Indented };
        new XmlSerializer(typeof(ApplicationEntrySerializer)).Serialize(writer, new ApplicationEntrySerializer(entries));
    }

    public static void SerializeApplicationEntriesToJson(string filename, IEnumerable<ApplicationUninstallerEntry> items) =>
        LocalFile.Replace(filename, stream => WriteJson(stream, items));

    public static void WriteJson(Stream stream, IEnumerable<ApplicationUninstallerEntry> items)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(items);
        using var writer = new Utf8JsonWriter(stream, JsonOptions);
        WriteJson(writer, items);
    }

    public static string SerializeApplicationEntriesToJson(IEnumerable<ApplicationUninstallerEntry> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, JsonOptions);
        WriteJson(writer, items);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // The export format is explicit. Adding a property to the internal application
    // model must not publish it, including internal registry and package metadata.
    private static void WriteJson(Utf8JsonWriter writer, IEnumerable<ApplicationUninstallerEntry> items)
    {
        writer.WriteStartArray();
        foreach (var app in items)
        {
            writer.WriteStartObject();
            writer.WriteString(nameof(app.DisplayName), app.DisplayName);
            writer.WriteString(nameof(app.DisplayVersion), app.DisplayVersion);
            writer.WriteString(nameof(app.Publisher), app.Publisher);
            writer.WriteString(nameof(app.Comment), app.Comment);
            writer.WriteString("AboutUrl", app.WebsiteText);
            writer.WriteString(nameof(app.InstallLocation), app.InstallLocation);
            writer.WriteString(nameof(app.InstallSource), app.InstallSource);
            writer.WriteString(nameof(app.InstallDate), app.InstallDate == default ? null :
                app.InstallDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            writer.WriteNumber("EstimatedSizeKb", app.EstimatedSize.GetKbSize());
            writer.WriteString(nameof(app.UninstallString), app.UninstallString);
            writer.WriteString(nameof(app.QuietUninstallString), app.QuietUninstallString);
            writer.WriteString(nameof(app.UninstallerKind), app.UninstallerKind.ToString());
            writer.WriteString(nameof(app.UninstallerLocation), app.UninstallerLocation);
            writer.WriteString(nameof(app.Is64Bit), app.Is64Bit.ToString());
            writer.WriteBoolean(nameof(app.IsProtected), app.IsProtected);
            writer.WriteBoolean(nameof(app.IsRegistered), app.IsRegistered);
            writer.WriteBoolean(nameof(app.IsOrphaned), app.IsOrphaned);
            writer.WriteBoolean(nameof(app.IsUpdate), app.IsUpdate);
            writer.WriteBoolean(nameof(app.IsValid), app.IsValid);
            writer.WriteBoolean(nameof(app.IsWebBrowser), app.IsWebBrowser);
            writer.WriteBoolean(nameof(app.SystemComponent), app.SystemComponent);
            writer.WriteString(nameof(app.RegistryKeyName), app.RegistryKeyName);
            writer.WriteString(nameof(app.RegistryPath), app.RegistryPath);
            writer.WriteString(nameof(app.ParentKeyName), app.ParentKeyName);
            if (app.BundleProviderKey == Guid.Empty) writer.WriteNull(nameof(app.BundleProviderKey));
            else writer.WriteString(nameof(app.BundleProviderKey), app.BundleProviderKey);
            writer.WriteBoolean(nameof(app.QuietUninstallPossible), app.QuietUninstallPossible);
            writer.WriteBoolean(nameof(app.UninstallPossible), app.UninstallPossible);
            writer.WriteEndObject();
            if (writer.BytesPending >= 64 * 1024) writer.Flush();
        }
        writer.WriteEndArray();
        writer.Flush();
    }
}
