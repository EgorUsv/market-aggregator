using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Model;

public sealed class TickIdTests
{
    [Fact]
    public void Computes_a_stable_id_for_equivalent_keys()
    {
        var a = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00.1234567Z"), 100m, 1m);
        var b = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00.1234569Z"), 100m, 1m);

        Assert.Equal(TickId.Compute(a), TickId.Compute(b));
    }

    [Fact]
    public void Computes_different_ids_for_different_ticks()
    {
        var a = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00Z"), 100m, 1m);
        var b = new TickDeduplicationKey("alpha", "BTC/USD", DateTimeOffset.Parse("2026-06-01T12:00:00Z"), 101m, 1m);

        Assert.NotEqual(TickId.Compute(a), TickId.Compute(b));
    }
}
