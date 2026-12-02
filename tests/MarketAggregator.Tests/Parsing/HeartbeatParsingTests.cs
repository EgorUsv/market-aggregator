using System.Text;
using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Parsing.Beta;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Parsing;

public sealed class HeartbeatParsingTests
{
    private static readonly DateTimeOffset ReceivedAt = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    [Fact]
    public void Alpha_heartbeat_is_a_service_message()
    {
        var output = new ParseOutput();
        var result = new AlphaQuoteParser(new AlphaQuoteNormalizer())
            .Parse(Encoding.UTF8.GetBytes("""{"event":"heartbeat"}"""), "alpha", ReceivedAt, output);

        Assert.Equal(ParseStatus.Ignored, result.Status);
        Assert.Equal("heartbeat", result.MessageType);
        Assert.Empty(output.Quotes);
    }

    [Fact]
    public void Alpha_unknown_event_is_rejected()
    {
        var result = new AlphaQuoteParser(new AlphaQuoteNormalizer())
            .Parse(Encoding.UTF8.GetBytes("""{"event":"liquidation"}"""), "alpha", ReceivedAt, new ParseOutput());

        Assert.Equal(ParseStatus.Rejected, result.Status);
        Assert.Equal(RejectReason.UnsupportedFormat, result.Reason);
    }

    [Fact]
    public void Beta_heartbeat_is_a_service_message()
    {
        var output = new ParseOutput();
        var result = new BetaQuoteParser(new BetaQuoteNormalizer())
            .Parse(Encoding.UTF8.GetBytes("""{"e":"hb","t":1780315200000}"""), "beta", ReceivedAt, output);

        Assert.Equal(ParseStatus.Ignored, result.Status);
        Assert.Empty(output.Quotes);
    }
}
