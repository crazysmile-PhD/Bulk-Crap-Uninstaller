#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UninstallTools.Factory.Json;

// Scoop accepts a single path, a list of paths, or rows [path, alias, options].
// An alias or an argument must never be interpreted as another executable.
internal sealed class DynamicStringArrayConverter : JsonConverter<string[]>
{
    public override string[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return [reader.GetString()!];
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a string or an array.");

        var paths = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
                paths.Add(reader.GetString()!);
            else if (reader.TokenType == JsonTokenType.StartArray)
            {
                if (FirstPath(ref reader) is { } file) paths.Add(file);
            }
            else reader.Skip();
        }
        return paths.ToArray();
    }

    private static string? FirstPath(ref Utf8JsonReader reader)
    {
        string? result = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (result == null && reader.TokenType == JsonTokenType.String)
                result = reader.GetString();
            else if (result == null && reader.TokenType == JsonTokenType.StartArray)
                result = FirstPath(ref reader);
            else reader.Skip();
        }
        return result;
    }

    public override void Write(Utf8JsonWriter writer, string[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var path in value) writer.WriteStringValue(path);
        writer.WriteEndArray();
    }
}
