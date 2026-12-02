using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Alpha;

public sealed class AlphaQuoteNormalizer : IQuoteNormalizer<AlphaMessage>
{
    private const string HeartbeatEvent = "heartbeat";

    public ParseResult Normalize(AlphaMessage raw, string source, DateTimeOffset receivedAt, ParseOutput output)
    {
        if (raw.Event is not null)
        {
            return string.Equals(raw.Event, HeartbeatEvent, StringComparison.OrdinalIgnoreCase)
                ? ParseResult.Ignored(raw.Event)
                : ParseResult.Rejected(RejectReason.UnsupportedFormat);
        }

        if (raw.Symbol is null)
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        if (!TickerNormalizer.TryNormalize(raw.Symbol, out var ticker))
        {
            return ParseResult.Rejected(RejectReason.InvalidTicker);
        }

        if (raw.Price is null || raw.Volume is null)
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        if (raw.Timestamp.IsMissing)
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        if (!ExchangeTimestamps.TryFromIso8601(raw.Timestamp.Text, out var timestamp))
        {
            return ParseResult.Rejected(RejectReason.InvalidTimestamp);
        }

        output.AddQuote(new Tick
        {
            Source = source,
            Ticker = ticker,
            Price = raw.Price.Value,
            Volume = raw.Volume.Value,
            Timestamp = timestamp,
            ReceivedAt = receivedAt,
        });

        return ParseResult.Accepted();
    }
}
