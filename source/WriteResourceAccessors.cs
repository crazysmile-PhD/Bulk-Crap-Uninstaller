using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class WriteResourceAccessors : Task
{
    [Required] public ITaskItem[] Resources { get; set; }
    [Required] public string OutputFile { get; set; }

    public override bool Execute()
    {
        var code = new StringBuilder(@"#nullable enable
using System.Drawing;
using System.Globalization;
using System.Resources;
");
        foreach (var resource in Resources)
        {
            var manifest = resource.GetMetadata("ManifestResourceName");
            var access = resource.GetMetadata("Accessor");
            if (!Regex.IsMatch(manifest, @"\A[A-Za-z_]\w*(\.[A-Za-z_]\w*)+\z") ||
                (access != "public" && access != "internal"))
            {
                Log.LogError($"Invalid resource class '{manifest}' or access '{access}' for {resource.ItemSpec}.");
                continue;
            }
            var split = manifest.LastIndexOf('.');
            var name = manifest.Substring(split + 1);
            code.AppendLine($@"
namespace {manifest.Substring(0, split)}
{{
    {access} static class {name}
    {{
        {access} static ResourceManager ResourceManager {{ get; }} = new(""{manifest}"", typeof({name}).Assembly);
        {access} static CultureInfo? Culture {{ get; set; }}
");

            var getters = new HashSet<string>();
            foreach (var entry in XDocument.Load(resource.ItemSpec).Root.Elements("data"))
            {
                var key = (string)entry.Attribute("name") ?? "";
                var type = ResourceType(entry);
                if (!Regex.IsMatch(key, @"\A[A-Za-z_][\w.]*\z") || type == null)
                {
                    Log.LogError($"Unsupported resource key or type for '{key}' in {resource.ItemSpec}.");
                    continue;
                }

                var getter = type == "string" ? "GetString" : "GetObject";
                if (getters.Add(getter))
                {
                    var result = type == "string" ? "string" : "object";
                    code.AppendLine($"        private static {result} {getter}(string key) => " +
                        $"ResourceManager.{getter}(key, Culture) ?? throw new MissingManifestResourceException(key);");
                }
                var cast = type == "string" ? "" : $"({type})";
                code.AppendLine($"        {access} static {type} @{key.Replace('.', '_')} => {cast}{getter}(\"{key}\");");
            }
            code.AppendLine("    }");
            code.AppendLine("}");
        }

        if (Log.HasLoggedErrors) return false;
        File.WriteAllText(OutputFile, code.ToString());
        return true;
    }

    private static string ResourceType(XElement entry)
    {
        var type = ((string)entry.Attribute("type") ?? "System.String").Split(',')[0];
        if (type == "System.Resources.ResXFileRef")
        {
            var parts = ((string)entry.Element("value") ?? "").Split(';');
            if (parts.Length < 2) return null;
            type = parts[1].Split(',')[0];
        }

        switch (type)
        {
            case "System.String": return "string";
            case "System.Drawing.Bitmap": return "Bitmap";
            case "System.Drawing.Icon": return "Icon";
            default: return null;
        }
    }
}
