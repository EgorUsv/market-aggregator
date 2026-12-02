using MarketAggregator.Application.Parsing.Gamma;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Parsing;

public sealed class GammaParserTests
{
    private static readonly DateTimeOffset ReceivedAt = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static (ParseResult result, ParseOutput output) Parse(string json)
    {
        var parser = new GammaQuoteParser(new GammaQuoteNormalizer());
        var output = new ParseOutput();
        var result = parser.Parse(System.Text.Encoding.UTF8.GetBytes(json), "gamma", ReceivedAt, output);
        return (result, output);
    }

    [Fact]
    public void Parses_batch_of_trades_with_unix_us_timestamps()
    {
        var us = (DateTimeOffset.Parse("2026-06-01T12:00:00.123456Z").UtcTicks - 621_355_968_000_000_000L) / 10L;
        var (result, output) = Parse(
            $$"""{"type":"trades","data":[{"ticker":"SOL/USD","last":"146.07","size":10.5,"ts":{{us}}},{"ticker":"XRP/USD","last":"0.5231","size":100,"ts":{{us}}}]}""");

        Assert.Equal(ParseStatus.Accepted, result.Status);
        Assert.Equal(2, output.Quotes.Count);
        Assert.Equal("SOL/USD", output.Quotes[0].Ticker);
        Assert.Equal(146.07m, output.Quotes[0].Price);
        Assert.Equal("XRP/USD", output.Quotes[1].Ticker);
        Assert.Equal(0.5231m, output.Quotes[1].Price);
    }

    [Fact]
    public void Ignores_service_messages()
    {
        var (result, _) = Parse("""{"type":"heartbeat"}""");

        Assert.Equal(ParseStatus.Ignored, result.Status);
        Assert.Equal("heartbeat", result.MessageType);
    }

    [Fact]
    public void Rejects_unknown_message_type()
    {
        var (result, _) = Parse("""{"type":"orderbook","data":[]}""");

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.UnsupportedFormat, result.Reason);
    }

    [Fact]
    public void Records_per_trade_rejections_without_losing_good_trades()
    {
        var us = (DateTimeOffset.Parse("2026-06-01T12:00:00.123456Z").UtcTicks - 621_355_968_000_000_000L) / 10L;
        var (result, output) = Parse(
            $$"""{"type":"trades","data":[{"ticker":"SOL/USD","last":"146.07","size":10.5,"ts":{{us}}},{"ticker":"BAD","last":"1.0","size":1,"ts":{{us}}}]}""");

        Assert.Equal(ParseStatus.Accepted, result.Status);
        var tick = Assert.Single(output.Quotes);
        Assert.Equal("SOL/USD", tick.Ticker);
        Assert.Equal(RejectReason.InvalidTicker, Assert.Single(output.Rejections));
    }
}
