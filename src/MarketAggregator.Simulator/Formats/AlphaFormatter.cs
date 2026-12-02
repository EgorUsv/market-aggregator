using System.Buffers;
using System.Globalization;
using System.Text.Json;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Formats;

public sealed class AlphaFormatter : IQuoteFormatter
{
    private const string TimestampPattern = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";
    private const int InitialCapacity = 256;

    public ExchangeFormat Format => ExchangeFormat.Alpha;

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

    public byte[]? SerializeHeartbeat() => """{"event":"heartbeat"}"""u8.ToArray();

    private static void WriteQuote(Utf8JsonWriter writer, QuoteSample quote, MessageDefect defect)
    {
        writer.WriteStartObject();
        writer.WriteString(
            "symbol",
            defect == MessageDefect.EmptyTicker ? string.Empty : quote.Symbol.Replace('/', '-').ToUpperInvariant());
        writer.WriteNumber("price", defect == MessageDefect.NegativePrice ? -quote.Price : quote.Price);
        writer.WriteNumber("volume", quote.Volume);
        writer.WriteString("timestamp", quote.Timestamp.UtcDateTime.ToString(TimestampPattern, CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }
}
