using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Json;

public static class JsonFrameParser
{
    public static ParseResult Parse<TMessage>(
        ReadOnlySpan<byte> utf8Message,
        JsonTypeInfo<TMessage> typeInfo,
        string source,
        DateTimeOffset receivedAt,
        ParseOutput output,
        IQuoteNormalizer<TMessage> normalizer)
        where TMessage : class
    {
        if (!TryReadRootKind(utf8Message, out var root))
        {
            return ParseResult.Rejected(RejectReason.MalformedJson);
        }

        if (root != JsonTokenType.StartObject)
        {
            return ParseResult.Rejected(RejectReason.UnsupportedFormat);
        }

        TMessage? message;
        try
        {
            message = JsonSerializer.Deserialize(utf8Message, typeInfo);
        }
        catch (JsonException)
        {
            return ParseResult.Rejected(RejectReason.MalformedJson);
        }

        if (message is null)
        {
            return ParseResult.Rejected(RejectReason.MalformedJson);
        }

        return normalizer.Normalize(message, source, receivedAt, output);
    }

    private static bool TryReadRootKind(ReadOnlySpan<byte> utf8Message, out JsonTokenType root)
    {
        root = JsonTokenType.None;

        try
        {
            var reader = new Utf8JsonReader(utf8Message);
            if (!reader.Read())
            {
                return false;
            }

            root = reader.TokenType;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
