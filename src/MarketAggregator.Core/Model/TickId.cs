namespace MarketAggregator.Core.Model;

public readonly record struct TickId(Guid Value)
{
    public static TickId New() => new(Guid.NewGuid());
}