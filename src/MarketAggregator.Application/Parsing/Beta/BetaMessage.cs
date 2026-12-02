using System.Text.Json.Serialization;
using MarketAggregator.Application.Parsing.Json;

namespace MarketAggregator.Application.Parsing.Beta;

public sealed record BetaMessage
{
    [JsonPropertyName("e")]
    public string? Event { get; init; }

    [JsonPropertyName("s")]
    public string? Symbol { get; init; }

    [JsonPropertyName("p")]
    public string? Price { get; init; }

    [JsonPropertyName("q")]
    public string? Volume { get; init; }

    [JsonPropertyName("t")]
    public WireTime Timestamp { get; init; }
}

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(BetaMessage))]
public sealed partial class BetaJsonContext : JsonSerializerContext
{
}
