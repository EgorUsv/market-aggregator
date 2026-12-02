using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace MarketAggregator.Tests.Persistence;

public sealed class BatchWriterTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static Tick Tick(int n) => new()
    {
        Source = "alpha",
        Ticker = "BTC/USD",
        Price = 100m + n,
        Volume = 1m,
        Timestamp = Now.AddMilliseconds(n),
        ReceivedAt = Now,
    };

    private static AggregatorOptions Options() => new()
    {
        Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
        Buffer = { Capacity = 100 },
    };

    private static WriterOptions WriterOptions() => new()
    {
        BatchSize = 2,
        Linger = TimeSpan.FromSeconds(1),
        AttemptTimeout = TimeSpan.FromSeconds(1),
        StalledAfter = TimeSpan.FromSeconds(3),
    };

    [Fact]
    public async Task Permanent_write_error_poisons_the_batch_instead_of_losing_it_silently()
    {
        var options = Options();
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);
        var repository = new FakeTickRepository(
            (_, _) => Task.FromException<int>(new InvalidOperationException("table is gone")));

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            Substitute.For<IWriteErrorClassifier>(),
            WriterOptions(),
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        await buffer.OfferAsync(Tick(1), CancellationToken.None);
        await buffer.OfferAsync(Tick(2), CancellationToken.None);

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await WaitUntilAsync(() => stats.TicksPoisoned == 2, TimeSpan.FromSeconds(5));

        cts.Cancel();
        await run;

        Assert.Equal(2, stats.TicksPoisoned);
        Assert.Equal(0, stats.TicksWritten);
        Assert.Equal(1, repository.CallCount);
    }

    [Fact]
    public async Task Successful_write_accounts_inserted_and_database_duplicates()
    {
        var options = Options();
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);
        var repository = new FakeTickRepository((ticks, _) => Task.FromResult(ticks.Count - 1));

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            Substitute.For<IWriteErrorClassifier>(),
            WriterOptions(),
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        await buffer.OfferAsync(Tick(1), CancellationToken.None);
        await buffer.OfferAsync(Tick(2), CancellationToken.None);

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await WaitUntilAsync(() => stats.TicksWritten > 0, TimeSpan.FromSeconds(5));

        cts.Cancel();
        await run;

        Assert.Equal(1, stats.TicksWritten);
        Assert.Equal(1, stats.DuplicatesInDatabase);
        Assert.Equal(0, stats.TicksPoisoned);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition was not met within the timeout.");
            }

            await Task.Delay(10);
        }
    }
}
