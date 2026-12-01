using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Formats;

public enum ExchangeFormat
{
    Alpha,
    Beta,
    Gamma
}

public enum MessageDefect
{
    None,
    NegativePrice,
    EmptyTicker
}

public interface IQuoteFormatter
{
    ExchangeFormat Format { get; }

    int MaxQuotesPerMessage { get; }

    byte[] Serialize(IReadOnlyList<QuoteSample> quotes, MessageDefect defect = MessageDefect.None);

    byte[]? SerializeHeartbeat();
}
