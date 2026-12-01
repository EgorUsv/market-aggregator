namespace MarketAggregator.Simulator.Generation;

public sealed record QuoteSample(string Symbol, decimal Price, decimal Volume, DateTimeOffset Timestamp);

public enum StreamKind
{
    Quotes,
    Heartbeat,
    FaultAbort
}

public sealed record PublishedMessage(byte[] Payload, IReadOnlyList<QuoteSample> Quotes, StreamKind Kind = StreamKind.Quotes)
{
    public static PublishedMessage Control(StreamKind kind) => new([], [], kind);
}
