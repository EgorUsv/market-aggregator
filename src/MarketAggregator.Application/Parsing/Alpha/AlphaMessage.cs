using System.Text.Json.Serialization;
using MarketAggregator.Application.Parsing.Json;

namespace MarketAggregator.Application.Parsing.Alpha;

public sealed record AlphaMessage
{
    [JsonPropertyName("event")]
    public string? Event { get; init; }

    [JsonPropertyName("symbol")]
    public string? Symbol { get; init; }

    [JsonPropertyName("price")]
    public decimal? Price { get; init; }

    [JsonPropertyName("volume")]
    public decimal? Volume { get; init; }

    [JsonPropertyName("timestamp")]
    public WireTime Timestamp { get; init; }
}

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(AlphaMessage))]
public sealed partial class AlphaJsonContext : JsonSerializerContext
{
}
