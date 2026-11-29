namespace MarketAggregator.Core.Model;

public readonly record struct TickDeduplicationKey(string Source, string Ticker, DateTimeOffset Timestamp);
