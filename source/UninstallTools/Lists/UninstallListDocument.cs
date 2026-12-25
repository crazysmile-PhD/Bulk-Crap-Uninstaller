#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Klocman;

namespace UninstallTools.Lists;

// Missing fields such as Exclude, TargetPropertyId or Enabled change which programs get removed.
// Require every field exactly once before allowing any condition to participate in matching.
internal static class UninstallListDocument
{
    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreWhitespace = true
    };

    internal static UninstallList Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var text = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        while (text.Peek() is 0xFEFF or 0x200B or ' ' or '\t' or '\r' or '\n') text.Read();
        if (text.EndOfStream) throw new InvalidDataException("The uninstall list file is empty.");
        try
        {
            using var reader = XmlReader.Create(text, Settings);
            var root = XElement.Load(reader);
            RequireShape(root, nameof(UninstallList), 2);
            var list = new UninstallList { Enabled = Flag(root, nameof(UninstallList.Enabled)) };
            foreach (var node in Items(root, nameof(UninstallList.Filters)))
            {
                RequireShape(node, nameof(Filter), 4);
                var filter = new Filter
                {
                    Name = Text(node, nameof(Filter.Name)),
                    Exclude = Flag(node, nameof(Filter.Exclude)),
                    Enabled = Flag(node, nameof(Filter.Enabled))
                };
                foreach (var item in Items(node, nameof(Filter.ComparisonEntries)))
                {
                    RequireShape(item, nameof(FilterCondition), 5);
                    var name = Text(item, nameof(FilterCondition.ComparisonMethod));
                    if (!Enum.TryParse<ComparisonMethod>(name, out var method) || Enum.GetName(method) != name)
                        throw new InvalidDataException($"Unknown comparison method '{name}'.");
                    filter.ComparisonEntries.Add(new FilterCondition(Text(item, nameof(FilterCondition.FilterText)),
                        method, Text(item, nameof(FilterCondition.TargetPropertyId)))
                    {
                        InvertResults = Flag(item, nameof(FilterCondition.InvertResults)),
                        Enabled = Flag(item, nameof(FilterCondition.Enabled))
                    });
                }
                Validate(filter);
                list.Add(filter);
            }
            return list;
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or FormatException)
        {
            throw new InvalidDataException($"Invalid uninstall list. {ex.Message}", ex);
        }
    }

    private static void RequireShape(XElement element, string name, int fields)
    {
        if (element.Name != name || element.Elements().Count() != fields ||
            element.Attributes().Any(static a => !a.IsNamespaceDeclaration) ||
            element.Nodes().Any(static child => child is not XElement))
            throw new InvalidDataException($"Unexpected or missing fields in {name}.");
    }

    private static XElement Field(XElement parent, string name) =>
        parent.Element(name) is { HasAttributes: false } field ? field :
            throw new InvalidDataException($"Expected field {name}.");

    private static System.Collections.Generic.IEnumerable<XElement> Items(XElement parent, string name)
    {
        var field = Field(parent, name);
        if (field.Nodes().Any(static child => child is not XElement))
            throw new InvalidDataException($"Unexpected value in {name}.");
        return field.Elements();
    }

    private static string Text(XElement parent, string name) =>
        Field(parent, name) is { HasElements: false } value ? value.Value :
            throw new InvalidDataException($"Expected a value for {name}.");

    private static bool Flag(XElement parent, string name) => XmlConvert.ToBoolean(Text(parent, name));

    private static void Validate(Filter filter)
    {
        if (filter.Enabled && !filter.IsValid)
            throw new InvalidDataException($"Filter '{filter.Name}' has no active conditions or contains an invalid value.");
    }

    internal static void Save(string path, UninstallList list)
    {
        foreach (var filter in list.Filters) Validate(filter);
        LocalFile.Replace(path, stream => new XElement(nameof(UninstallList),
            new XElement(nameof(list.Filters), list.Filters.Select(f => new XElement(nameof(Filter),
                new XElement(nameof(f.Name), f.Name),
                new XElement(nameof(f.Exclude), f.Exclude),
                new XElement(nameof(f.ComparisonEntries), f.ComparisonEntries.Select(WriteCondition)),
                new XElement(nameof(f.Enabled), f.Enabled)))),
            new XElement(nameof(list.Enabled), list.Enabled)).Save(stream));
    }

    private static XElement WriteCondition(FilterCondition c) => new(nameof(FilterCondition),
        new XElement(nameof(c.InvertResults), c.InvertResults),
        new XElement(nameof(c.ComparisonMethod), c.ComparisonMethod.ToString()),
        new XElement(nameof(c.FilterText), c.FilterText),
        new XElement(nameof(c.TargetPropertyId), c.TargetPropertyId),
        new XElement(nameof(c.Enabled), c.Enabled));
}
