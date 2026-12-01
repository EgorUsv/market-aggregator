namespace MarketAggregator.Core.Model;

public sealed record BufferStatus(
    string Source,
    int Depth,
    int Capacity);
