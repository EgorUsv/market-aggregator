namespace MarketAggregator.Core.Model;

public sealed record Tick
{
    public TickId Id { get; init; }

    public string Source { get; init; } = string.Empty;

    public string Ticker { get; init; } = string.Empty;

    public decimal Price { get; init; }

    public decimal Volume { get; init; }

    public DateTimeOffset Timestamp { get; init; }

    public DateTimeOffset ReceivedAt { get; init; }
}
