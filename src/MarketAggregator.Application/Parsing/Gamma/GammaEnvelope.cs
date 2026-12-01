using System.Text.Json.Serialization;
using MarketAggregator.Application.Parsing.Json;

namespace MarketAggregator.Application.Parsing.Gamma;

public sealed record GammaEnvelope
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("data")]
    public IReadOnlyList<GammaTrade>? Data { get; init; }
}

public sealed record GammaTrade
{
    [JsonPropertyName("ticker")]
    public string? Ticker { get; init; }

    [JsonPropertyName("last")]
    public string? Last { get; init; }

    [JsonPropertyName("size")]
    public decimal? Size { get; init; }

    [JsonPropertyName("ts")]
    public WireTime Timestamp { get; init; }
}

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(GammaEnvelope))]
public sealed partial class GammaJsonContext : JsonSerializerContext
{
}
