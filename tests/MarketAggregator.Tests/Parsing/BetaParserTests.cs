using MarketAggregator.Application.Parsing.Beta;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Parsing;

public sealed class BetaParserTests
{
    private static readonly DateTimeOffset ReceivedAt = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static (ParseResult result, ParseOutput output) Parse(string json)
    {
        var parser = new BetaQuoteParser(new BetaQuoteNormalizer());
        var output = new ParseOutput();
        var result = parser.Parse(System.Text.Encoding.UTF8.GetBytes(json), "beta", ReceivedAt, output);
        return (result, output);
    }

    [Fact]
    public void Parses_valid_quote_with_string_price_and_unix_ms_timestamp()
    {
        var ms = DateTimeOffset.Parse("2026-06-01T12:00:00.123Z").ToUnixTimeMilliseconds();
        var (result, output) = Parse($$"""{"s":"ETH/USD","p":"3128.42","q":"2.5","t":{{ms}}}""");

        Assert.Equal(ParseStatus.Accepted, result.Status);
        var tick = Assert.Single(output.Quotes);
        Assert.Equal("ETH/USD", tick.Ticker);
        Assert.Equal(3128.42m, tick.Price);
        Assert.Equal(2.5m, tick.Volume);
        Assert.Equal("beta", tick.Source);
        Assert.Equal(ReceivedAt, tick.ReceivedAt);
    }

    [Fact]
    public void Rejects_non_numeric_price()
    {
        var ms = DateTimeOffset.Parse("2026-06-01T12:00:00Z").ToUnixTimeMilliseconds();
        var (result, _) = Parse($$"""{"s":"ETH/USD","p":"not-a-number","q":"2.5","t":{{ms}}}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.InvalidNumber, result.Reason);
    }

    [Fact]
    public void Rejects_string_timestamp()
    {
        var (result, _) = Parse("""{"s":"ETH/USD","p":"3128.42","q":"2.5","t":"2026-06-01T12:00:00Z"}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.InvalidTimestamp, result.Reason);
    }

    [Fact]
    public void Rejects_missing_volume()
    {
        var ms = DateTimeOffset.Parse("2026-06-01T12:00:00Z").ToUnixTimeMilliseconds();
        var (result, _) = Parse($$"""{"s":"ETH/USD","p":"3128.42","t":{{ms}}}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.MissingField, result.Reason);
    }
}
