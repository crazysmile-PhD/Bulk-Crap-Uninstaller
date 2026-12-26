using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Klocman;

namespace UninstallTools.Junk.Finders.Drive;

internal static class DefaultXml
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaxBytes
    };

    internal static bool Matches(string model, string profile)
    {
        try
        {
            var template = Read(model);
            var actual = Read(profile);
            if (template?.Root is not { } templateRoot || actual?.Root is not { } actualRoot ||
                templateRoot.Name != "NotepadPlus" || actualRoot.Name != "NotepadPlus") return false;

            // Notepad++ records the model's modification date when refreshing the user's XML.
            const string date = "modelFileLastModifiedDate";
            if (actualRoot.Attribute(date) is { } stamp && templateRoot.Attribute(date) == null)
            {
                if (!DateOnly.TryParseExact(stamp.Value, "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _)) return false;
                stamp.Remove();
            }

            return template.Declaration?.ToString() == actual.Declaration?.ToString() &&
                   XNode.DeepEquals(template, actual);
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is XmlException or InvalidDataException)
        {
            return false;
        }
    }

    private static XDocument? Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is 0 or > MaxBytes) return null;
        using var reader = XmlReader.Create(stream, Settings);
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        document.Nodes().OfType<XText>().Remove();
        foreach (var element in document.Descendants())
        {
            // Bound recursion in DeepEquals, even for a malformed or unrelated profile.
            if (element.Ancestors().Skip(64).Any()) return null;
            if (!element.HasElements)
            {
                // An explicit empty start/end pair and a self-closing tag are equivalent.
                if (!element.IsEmpty && element.FirstNode == null) element.RemoveNodes();
                continue;
            }

            // Ignore indentation only in element-only content. Preserve whitespace in
            // keyword lists, mixed content, CDATA and explicitly space-preserving nodes.
            if (element.AncestorsAndSelf().Any(static e => (string?)e.Attribute(XNamespace.Xml + "space") == "preserve"))
                continue;
            if (element.Nodes().OfType<XText>().All(static t =>
                    t.NodeType == XmlNodeType.Text && t.Value.AsSpan().Trim(" \t\r\n").IsEmpty))
                element.ReplaceNodes(element.Nodes().Where(static n => n is not XText));
        }
        return document;
    }
}
