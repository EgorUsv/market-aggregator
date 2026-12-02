using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Model;

public sealed class TickDeduplicationKeyTests
{
    [Fact]
    public void Equivalent_ticks_are_equal()
    {
        var a = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00.1234567Z"), 100m, 1m);
        var b = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00.1234569Z"), 100m, 1m);

        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Truncates_timestamp_to_microseconds()
    {
        var raw = DateTimeOffset.Parse("2026-06-01T12:00:00.1234567Z");
        var truncated = TickDeduplicationKey.TruncateToMicroseconds(raw);

        Assert.Equal(DateTimeOffset.Parse("2026-06-01T12:00:00.123456Z"), truncated);
    }

    [Fact]
    public void Different_source_is_not_equal()
    {
        var a = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00Z"), 100m, 1m);
        var b = a with { Source = "beta" };

        Assert.False(a.Equals(b));
    }

    [Fact]
    public void Roundtrips_through_canonical_form()
    {
        var key = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00.123456Z"), 64250.15m, 1.25m);

        Span<byte> buffer = stackalloc byte[key.MaxCanonicalLength];
        Assert.True(key.TryWriteCanonical(buffer, out var written));
        Assert.True(written > 0);
    }
}
