using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Beta;

public sealed class BetaQuoteNormalizer : IQuoteNormalizer<BetaMessage>
{
    private const string HeartbeatEvent = "hb";

    public ParseResult Normalize(BetaMessage raw, string source, DateTimeOffset receivedAt, ParseOutput output)
    {
        if (raw.Event is not null)
        {
            return string.Equals(raw.Event, HeartbeatEvent, StringComparison.Ordinal)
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

        if (!WireDecimal.TryParse(raw.Price, out var price))
        {
            return ParseResult.Rejected(RejectReason.InvalidNumber);
        }

        if (!WireDecimal.TryParse(raw.Volume, out var volume))
        {
            return ParseResult.Rejected(RejectReason.InvalidNumber);
        }

        if (raw.Timestamp.IsMissing)
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        if (!raw.Timestamp.HasInt64
            || !ExchangeTimestamps.TryFromUnixMilliseconds(raw.Timestamp.Value, out var timestamp))
        {
            return ParseResult.Rejected(RejectReason.InvalidTimestamp);
        }

        output.AddQuote(new Tick
        {
            Source = source,
            Ticker = ticker,
            Price = price,
            Volume = volume,
            Timestamp = timestamp,
            ReceivedAt = receivedAt,
        });

        return ParseResult.Accepted();
    }
}
