using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Gamma;

public sealed class GammaQuoteNormalizer : IQuoteNormalizer<GammaEnvelope>
{
    private const string TradesType = "trades";

    private static readonly HashSet<string> ServiceTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "heartbeat",
        "ping",
        "pong",
        "ack",
        "subscribed",
    };

    public ParseResult Normalize(GammaEnvelope raw, string source, DateTimeOffset receivedAt, ParseOutput output)
    {
        var messageType = raw.Type;
        if (string.IsNullOrEmpty(messageType))
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        if (!string.Equals(messageType, TradesType, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceTypes.Contains(messageType)
                ? ParseResult.Ignored(messageType)
                : ParseResult.Rejected(RejectReason.UnsupportedFormat);
        }

        var trades = raw.Data;
        if (trades is null)
        {
            return ParseResult.Rejected(RejectReason.MissingField);
        }

        foreach (var trade in trades)
        {
            if (trade is null)
            {
                output.AddRejection(RejectReason.MalformedJson);
                continue;
            }

            NormalizeTrade(trade, source, receivedAt, output);
        }

        return ParseResult.Accepted();
    }

    private static void NormalizeTrade(GammaTrade trade, string source, DateTimeOffset receivedAt, ParseOutput output)
    {
        if (trade.Ticker is null)
        {
            output.AddRejection(RejectReason.MissingField);
            return;
        }

        if (!TickerNormalizer.TryNormalize(trade.Ticker, out var ticker))
        {
            output.AddRejection(RejectReason.InvalidTicker);
            return;
        }

        if (trade.Last is null)
        {
            output.AddRejection(RejectReason.MissingField);
            return;
        }

        if (!WireDecimal.TryParse(trade.Last, out var price))
        {
            output.AddRejection(RejectReason.InvalidNumber);
            return;
        }

        if (trade.Size is null)
        {
            output.AddRejection(RejectReason.MissingField);
            return;
        }

        if (trade.Timestamp.IsMissing)
        {
            output.AddRejection(RejectReason.MissingField);
            return;
        }

        if (!trade.Timestamp.HasInt64
            || !ExchangeTimestamps.TryFromUnixMicroseconds(trade.Timestamp.Value, out var timestamp))
        {
            output.AddRejection(RejectReason.InvalidTimestamp);
            return;
        }

        output.AddQuote(new Tick
        {
            Source = source,
            Ticker = ticker,
            Price = price,
            Volume = trade.Size.Value,
            Timestamp = timestamp,
            ReceivedAt = receivedAt,
        });
    }
}
