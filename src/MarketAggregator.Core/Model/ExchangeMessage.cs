namespace MarketAggregator.Core.Model;

public enum ExchangeMessageKind
{
    Text,
    Binary,
    Oversize,
}

public readonly record struct ExchangeMessage(ReadOnlyMemory<byte> Payload, ExchangeMessageKind Kind);
