using MarketAggregator.Application.Parsing;

namespace MarketAggregator.Tests.Parsing;

public sealed class ExchangeTimestampsTests
{
    [Fact]
    public void Parses_iso8601_microsecond_utc_string()
    {
        var ok = ExchangeTimestamps.TryFromIso8601("2026-06-01T12:30:45.123456Z", out var timestamp);

        Assert.True(ok);
        Assert.Equal(DateTimeOffset.Parse("2026-06-01T12:30:45.123456Z"), timestamp);
    }

    [Fact]
    public void Parses_iso8601_with_timezone_offset()
    {
        Assert.True(ExchangeTimestamps.TryFromIso8601("2026-06-01T15:30:45+03:00", out var timestamp));
        Assert.Equal(DateTimeOffset.Parse("2026-06-01T12:30:45Z"), timestamp);
    }

    [Fact]
    public void Parses_iso8601_without_fractional_seconds()
    {
        Assert.True(ExchangeTimestamps.TryFromIso8601("2026-06-01T12:30:45Z", out var timestamp));
        Assert.Equal(DateTimeOffset.Parse("2026-06-01T12:30:45Z"), timestamp);
    }

    [Fact]
    public void Converts_unix_milliseconds()
    {
        var ms = DateTimeOffset.Parse("2026-06-01T12:30:45.123Z").ToUnixTimeMilliseconds();

        Assert.True(ExchangeTimestamps.TryFromUnixMilliseconds(ms, out var timestamp));
        Assert.Equal(DateTimeOffset.Parse("2026-06-01T12:30:45.123Z"), timestamp);
    }

    [Fact]
    public void Converts_unix_microseconds()
    {
        var expected = DateTimeOffset.Parse("2026-06-01T12:30:45.123456Z");
        var us = (expected.UtcTicks - 621_355_968_000_000_000L) / 10L;

        Assert.True(ExchangeTimestamps.TryFromUnixMicroseconds(us, out var timestamp));
        Assert.Equal(expected, timestamp);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-date")]
    [InlineData("12:30:45")]
    public void Rejects_non_timestamp_strings(string? text)
    {
        Assert.False(ExchangeTimestamps.TryFromIso8601(text, out _));
    }
}
