using MarketAggregator.Application.Parsing;

namespace MarketAggregator.Tests.Parsing;

public sealed class TickerNormalizerTests
{
    [Fact]
    public void Normalizes_uppercases_and_canonicalizes_separator()
    {
        var ok = TickerNormalizer.TryNormalize("btc/usd", out var ticker);

        Assert.True(ok);
        Assert.Equal("BTC/USD", ticker);
    }

    [Theory]
    [InlineData("btc-usd")]
    [InlineData("BTC_USD")]
    [InlineData("btc usd")]
    [InlineData("btc/USD")]
    public void Normalizes_alternate_separators_to_slash(string raw)
    {
        Assert.True(TickerNormalizer.TryNormalize(raw, out var ticker));
        Assert.Equal("BTC/USD", ticker);
    }

    [Fact]
    public void Trims_surrounding_whitespace()
    {
        Assert.True(TickerNormalizer.TryNormalize("  btc/usd  ", out var ticker));
        Assert.Equal("BTC/USD", ticker);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("BTC")]
    [InlineData("/USD")]
    [InlineData("BTC/")]
    [InlineData("BTC//USD")]
    [InlineData("BTC-USDT-EUR")]
    [InlineData("BTC\u0000USD")]
    public void Rejects_invalid_or_malformed_tickers(string? raw)
    {
        Assert.False(TickerNormalizer.TryNormalize(raw!, out _));
    }
}
