using System.Collections.Concurrent;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketAggregator.Tests.Services;

public sealed class DeduplicationServiceConcurrencyTests
{
    private static readonly DateTimeOffset Base = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    [Fact]
    public async Task Concurrent_duplicates_from_many_threads_yield_exactly_one_accept()
    {
        var time = new FakeTimeProvider(Base);
        var dedup = new DeduplicationService(
            new DeduplicationOptions
            {
                Window = TimeSpan.FromMinutes(2),
                CleanupInterval = TimeSpan.FromSeconds(15),
                MaxEntries = 1_000_000,
            },
            time);

        var key = new TickDeduplicationKey("alpha", "BTC/USD", Base, 100m, 1m);

        const int threads = 64;
        var outcomes = new ConcurrentBag<DeduplicationService.Outcome>();
        var tasks = Enumerable.Range(0, threads)
            .Select(_ => Task.Run(() => outcomes.Add(dedup.TryAdd(key))))
            .ToArray();

        await Task.WhenAll(tasks);

        Assert.Equal(threads, outcomes.Count);
        Assert.Equal(1, outcomes.Count(o => o == DeduplicationService.Outcome.Accepted));
        Assert.Equal(threads - 1, outcomes.Count(o => o == DeduplicationService.Outcome.Duplicate));
        Assert.Equal(0, outcomes.Count(o => o == DeduplicationService.Outcome.Overflow));
        Assert.Equal(1, dedup.Entries);
    }

    [Fact]
    public async Task Concurrent_distinct_keys_are_all_accepted()
    {
        var time = new FakeTimeProvider(Base);
        var dedup = new DeduplicationService(
            new DeduplicationOptions
            {
                Window = TimeSpan.FromMinutes(2),
                CleanupInterval = TimeSpan.FromSeconds(15),
                MaxEntries = 1_000_000,
            },
            time);

        const int threads = 64;
        var outcomes = new ConcurrentBag<DeduplicationService.Outcome>();

        var tasks = Enumerable.Range(0, threads)
            .Select(i => Task.Run(() =>
            {
                var key = new TickDeduplicationKey("alpha", "BTC/USD", Base, 100m + i, 1m);
                outcomes.Add(dedup.TryAdd(key));
            }))
            .ToArray();

        await Task.WhenAll(tasks);

        Assert.Equal(threads, outcomes.Count);
        Assert.All(outcomes, o => Assert.Equal(DeduplicationService.Outcome.Accepted, o));
        Assert.Equal(threads, dedup.Entries);
    }
}
