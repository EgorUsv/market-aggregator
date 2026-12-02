using MarketAggregator.Application.Services;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketAggregator.Tests.Services;

public sealed class DeduplicationServiceTests
{
    private static readonly DateTimeOffset Base = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private readonly FakeTimeProvider _time = new(Base);

    private DeduplicationService Create(TimeSpan? window = null, int maxEntries = 500_000)
        => new(new DeduplicationOptions
        {
            Window = window ?? TimeSpan.FromMinutes(2),
            CleanupInterval = TimeSpan.FromSeconds(15),
            MaxEntries = maxEntries,
        }, _time);

    private static TickDeduplicationKey Key(string ticker, decimal price, decimal volume)
        => new("alpha", ticker, Base, price, volume);

    [Fact]
    public void First_occurrence_is_accepted()
    {
        Assert.Equal(DeduplicationService.Outcome.Accepted, Create().TryAdd(Key("BTC/USD", 100m, 1m)));
    }

    [Fact]
    public void Second_occurrence_within_window_is_duplicate()
    {
        var dedup = Create();
        var key = Key("BTC/USD", 100m, 1m);

        dedup.TryAdd(key);
        Assert.Equal(DeduplicationService.Outcome.Duplicate, dedup.TryAdd(key));
    }

    [Fact]
    public void Same_ticker_different_price_is_not_a_duplicate()
    {
        var dedup = Create();

        Assert.Equal(DeduplicationService.Outcome.Accepted, dedup.TryAdd(Key("BTC/USD", 100m, 1m)));
        Assert.Equal(DeduplicationService.Outcome.Accepted, dedup.TryAdd(Key("BTC/USD", 101m, 1m)));
    }

    [Fact]
    public void Expired_entries_are_reaccepted_after_window()
    {
        var dedup = Create(TimeSpan.FromMinutes(2));
        var key = Key("BTC/USD", 100m, 1m);

        dedup.TryAdd(key);

        _time.Advance(TimeSpan.FromMinutes(3));

        Assert.Equal(DeduplicationService.Outcome.Accepted, dedup.TryAdd(key));
    }

    [Fact]
    public void Expired_entries_are_removed_by_cleanup()
    {
        var dedup = Create(TimeSpan.FromMinutes(2));
        dedup.TryAdd(Key("BTC/USD", 100m, 1m));
        Assert.Equal(1, dedup.Entries);

        _time.Advance(TimeSpan.FromMinutes(3));

        Assert.Equal(1, dedup.RemoveExpired());
        Assert.Equal(0, dedup.Entries);
    }

    [Fact]
    public void Overflow_when_max_entries_is_reached()
    {
        var dedup = Create(maxEntries: 2);

        Assert.Equal(DeduplicationService.Outcome.Accepted, dedup.TryAdd(Key("BTC/USD", 1m, 1m)));
        Assert.Equal(DeduplicationService.Outcome.Accepted, dedup.TryAdd(Key("BTC/USD", 2m, 1m)));
        Assert.Equal(DeduplicationService.Outcome.Overflow, dedup.TryAdd(Key("BTC/USD", 3m, 1m)));
        Assert.Equal(1, dedup.OverflowCount);
    }
}
