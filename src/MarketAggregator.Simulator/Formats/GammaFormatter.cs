using System.Buffers;
using System.Globalization;
using System.Text.Json;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Formats;

public sealed class GammaFormatter : IQuoteFormatter
{
    private const string DecimalPattern = "0.######";
    private const long UnixEpochTicks = 621_355_968_000_000_000L;
    private const int InitialCapacity = 256;
    private static readonly byte[] HeartbeatPayload = """{"type":"heartbeat"}"""u8.ToArray();

    public ExchangeFormat Format => ExchangeFormat.Gamma;

    public int MaxQuotesPerMessage => 5;

    public byte[] Serialize(IReadOnlyList<QuoteSample> quotes, MessageDefect defect = MessageDefect.None)
    {
        var buffer = new ArrayBufferWriter<byte>(quotes.Count <= 1 ? InitialCapacity : 96 * quotes.Count);
        using var writer = new Utf8JsonWriter(buffer);

        writer.WriteStartObject();
        writer.WriteString("type", "trades");
        writer.WriteStartArray("data");
        foreach (var quote in quotes)
        {
            WriteTick(writer, quote, defect);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    public byte[] SerializeHeartbeat() => HeartbeatPayload;

    private static void WriteTick(Utf8JsonWriter writer, QuoteSample quote, MessageDefect defect)
    {
        writer.WriteStartObject();
        writer.WriteString("ticker", defect == MessageDefect.EmptyTicker ? string.Empty : quote.Symbol);
        writer.WriteString("last", Price(quote, defect));
        writer.WriteNumber("size", quote.Volume);
        writer.WriteNumber("ts", UnixMicroseconds(quote.Timestamp));
        writer.WriteEndObject();
    }

    private static string Price(QuoteSample quote, MessageDefect defect)
    {
        var price = defect == MessageDefect.NegativePrice ? -quote.Price : quote.Price;
        return price.ToString(DecimalPattern, CultureInfo.InvariantCulture);
    }

    private static long UnixMicroseconds(DateTimeOffset value) => (value.UtcTicks - UnixEpochTicks) / 10L;
}
