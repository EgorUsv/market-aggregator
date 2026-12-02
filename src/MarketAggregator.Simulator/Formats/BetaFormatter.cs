using System.Buffers;
using System.Globalization;
using System.Text.Json;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Formats;

public sealed class BetaFormatter : IQuoteFormatter
{
    private const string DecimalPattern = "0.######";
    private const int InitialCapacity = 256;

    public ExchangeFormat Format => ExchangeFormat.Beta;

    public int MaxQuotesPerMessage => 1;

    public byte[] Serialize(IReadOnlyList<QuoteSample> quotes, MessageDefect defect = MessageDefect.None)
    {
        var buffer = new ArrayBufferWriter<byte>(quotes.Count <= 1 ? InitialCapacity : 96 * quotes.Count);
        using var writer = new Utf8JsonWriter(buffer);

        if (quotes.Count == 1)
        {
            WriteQuote(writer, quotes[0], defect);
        }
        else
        {
            writer.WriteStartArray();
            foreach (var quote in quotes)
            {
                WriteQuote(writer, quote, defect);
            }

            writer.WriteEndArray();
        }

        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    public byte[]? SerializeHeartbeat()
        => System.Text.Encoding.UTF8.GetBytes($$"""{"e":"hb","t":{{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}}}""");

    private static void WriteQuote(Utf8JsonWriter writer, QuoteSample quote, MessageDefect defect)
    {
        writer.WriteStartObject();
        writer.WriteString(
            "s",
            defect == MessageDefect.EmptyTicker ? string.Empty : quote.Symbol.Replace('/', '_').ToLowerInvariant());
        writer.WriteString("p", Price(quote, defect));
        writer.WriteString("q", quote.Volume.ToString(DecimalPattern, CultureInfo.InvariantCulture));
        writer.WriteNumber("t", quote.Timestamp.ToUnixTimeMilliseconds());
        writer.WriteEndObject();
    }

    private static string Price(QuoteSample quote, MessageDefect defect)
    {
        var price = defect == MessageDefect.NegativePrice ? -quote.Price : quote.Price;
        return price.ToString(DecimalPattern, CultureInfo.InvariantCulture);
    }
}
