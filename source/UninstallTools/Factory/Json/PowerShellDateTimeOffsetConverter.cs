using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UninstallTools.Factory.Json
{
    internal class PowerShellDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var value = reader.GetString();

                if (value.StartsWith("/", StringComparison.Ordinal))
                {
                    var timestamp = long.Parse(value.Substring(6, value.Length - 8));
                    return DateTimeOffset.FromUnixTimeMilliseconds(timestamp);
                }

                else
                {
                    return DateTimeOffset.Parse(value);
                }
            }

            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                var clone = reader;
                reader.Skip();
                while (clone.Read() && clone.TokenType != JsonTokenType.EndObject)
                {
                    if (clone.TokenType == JsonTokenType.PropertyName && clone.GetString() == "value")
                    {
                        _ = clone.Read();
                        var value = clone.GetString();
                        var timestamp = long.Parse(value.Substring(6, value.Length - 8));
                        return DateTimeOffset.FromUnixTimeMilliseconds(timestamp);
                    }
                }
            }

            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        {
            throw new NotImplementedException();
        }
    }
}
