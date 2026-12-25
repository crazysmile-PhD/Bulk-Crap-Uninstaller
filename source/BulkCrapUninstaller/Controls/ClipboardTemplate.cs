#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UninstallTools;

namespace BulkCrapUninstaller.Controls;

// Resolve named fields once per edit. Never inspect unrelated metadata on every selected entry.
internal static class ClipboardTemplate
{
    internal static string Render(string pattern, IEnumerable<ApplicationUninstallerEntry> entries)
    {
        var fields = new List<ApplicationProperty>();
        var format = new StringBuilder(pattern.Length);
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '{')
            {
                format.Append(pattern[i]);
                continue;
            }
            if (i + 1 < pattern.Length && pattern[i + 1] == '{')
            {
                format.Append("{{");
                i++;
                continue;
            }

            var end = pattern.IndexOf('}', i + 1, StringComparison.Ordinal);
            if (end < 0) throw new FormatException(pattern[i..]);
            var name = pattern[(i + 1)..end];
            var field = ApplicationProperty.All.FirstOrDefault(p => p.Id == name)
                ?? throw new FormatException(pattern[i..(end + 1)]);
            var index = fields.IndexOf(field);
            if (index < 0)
            {
                index = fields.Count;
                fields.Add(field);
            }
            format.Append('{').Append(index.ToString(CultureInfo.InvariantCulture)).Append('}');
            i = end;
        }

        var template = CompositeFormat.Parse(format.ToString());
        var values = new object?[fields.Count];
        var result = new StringBuilder();
        var first = true;
        foreach (var entry in entries)
        {
            for (var i = 0; i < fields.Count; i++)
                values[i] = fields[i].Read(entry);
            if (!first) result.AppendLine();
            first = false;
            result.AppendFormat(CultureInfo.CurrentCulture, template, values);
        }
        return result.ToString();
    }
}
