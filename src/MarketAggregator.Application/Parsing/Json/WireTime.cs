using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketAggregator.Application.Parsing.Json;

[JsonConverter(typeof(WireTimeConverter))]
public readonly struct WireTime
{
    public WireTime(JsonTokenType jsonType, string? text, long value, bool hasInt64)
    {
        JsonType = jsonType;
        Text = text;
        Value = value;
        HasInt64 = hasInt64;
    }

    public JsonTokenType JsonType { get; }

    public string? Text { get; }

    public long Value { get; }

    public bool HasInt64 { get; }

    public bool IsMissing => JsonType is JsonTokenType.None or JsonTokenType.Null;
}

public sealed class WireTimeConverter : JsonConverter<WireTime>
{
    public override WireTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var token = reader.TokenType;
        switch (token)
        {
            case JsonTokenType.String:
                return new WireTime(token, reader.GetString(), 0, false);

            case JsonTokenType.Number when reader.TryGetInt64(out var value):
                return new WireTime(token, null, value, true);

            case JsonTokenType.Null:
                return new WireTime(token, null, 0, false);

            default:
                if (token is JsonTokenType.StartObject or JsonTokenType.StartArray)
                {
                    reader.Skip();
                }

                return new WireTime(token, null, 0, false);
        }
    }

    public override void Write(Utf8JsonWriter writer, WireTime value, JsonSerializerOptions options)
        => throw new NotSupportedException("Quotes are read-only: serializing WireTime is not supported.");
}
