using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Parsing;

public sealed class AlphaParserTests
{
    private static readonly DateTimeOffset ReceivedAt = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static (ParseResult result, ParseOutput output) Parse(string json)
    {
        var parser = new AlphaQuoteParser(new AlphaQuoteNormalizer());
        var output = new ParseOutput();
        var result = parser.Parse(System.Text.Encoding.UTF8.GetBytes(json), "alpha", ReceivedAt, output);
        return (result, output);
    }

    [Fact]
    public void Parses_valid_quote_and_normalizes_fields()
    {
        var (result, output) = Parse(
            """{"symbol":"btc-usd","price":64250.15,"volume":1.25,"timestamp":"2026-06-01T12:00:00.123456Z"}""");

        Assert.Equal(ParseStatus.Accepted, result.Status);
        var tick = Assert.Single(output.Quotes);
        Assert.Equal("BTC/USD", tick.Ticker);
        Assert.Equal(64250.15m, tick.Price);
        Assert.Equal(1.25m, tick.Volume);
        Assert.Equal("alpha", tick.Source);
        Assert.Equal(ReceivedAt, tick.ReceivedAt);
    }

    [Fact]
    public void Rejects_missing_symbol()
    {
        var (result, _) = Parse(
            """{"price":64250.15,"volume":1.25,"timestamp":"2026-06-01T12:00:00Z"}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.MissingField, result.Reason);
    }

    [Fact]
    public void Rejects_missing_price()
    {
        var (result, _) = Parse(
            """{"symbol":"BTC/USD","volume":1.25,"timestamp":"2026-06-01T12:00:00Z"}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.MissingField, result.Reason);
    }

    [Fact]
    public void Rejects_invalid_timestamp()
    {
        var (result, _) = Parse(
            """{"symbol":"BTC/USD","price":64250.15,"volume":1.25,"timestamp":"garbage"}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.InvalidTimestamp, result.Reason);
    }

    [Fact]
    public void Rejects_malformed_json()
    {
        var (result, _) = Parse("""{"symbol":"BTC/USD","price":""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.MalformedJson, result.Reason);
    }

    [Fact]
    public void Rejects_non_object_root()
    {
        var (result, _) = Parse("""[{"symbol":"BTC/USD"}]""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.UnsupportedFormat, result.Reason);
    }
}
