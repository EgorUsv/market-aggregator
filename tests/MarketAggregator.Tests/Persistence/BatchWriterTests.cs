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

        Assert.Equal(3, repository.CallCount);
    }

    [Fact]
    public async Task Permanent_error_on_one_row_poisons_only_that_row_and_writes_the_rest()
    {
        var options = Options();
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);
        var written = new List<Tick>();
        var repository = new FakeTickRepository((ticks, _) =>
        {
            if (ticks.Any(static t => t.Price == 105m))
            {
                return Task.FromException<int>(new InvalidOperationException("numeric field overflow"));
            }

            lock (written)
            {
                written.AddRange(ticks);
            }

            return Task.FromResult(ticks.Count);
        });

        var writerOptions = WriterOptions();
        writerOptions.BatchSize = 8;

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            Substitute.For<IWriteErrorClassifier>(),
            writerOptions,
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        for (var n = 1; n <= 8; n++)
        {
            await buffer.OfferAsync(Tick(n), CancellationToken.None);
        }

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await WaitUntilAsync(() => stats.TicksWritten + stats.TicksPoisoned == 8, TimeSpan.FromSeconds(5));

        cts.Cancel();
        await run;

        Assert.Equal(1, stats.TicksPoisoned);
        Assert.Equal(7, stats.TicksWritten);
        Assert.Equal(0, stats.TicksDropped);
        Assert.DoesNotContain(written, static t => t.Price == 105m);
        Assert.Equal(7, written.Select(static t => t.Price).Distinct().Count());
    }

    [Fact]
    public async Task Shutdown_while_database_is_down_accounts_every_held_and_buffered_tick()
    {
        var options = Options();
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);
        var classifier = Substitute.For<IWriteErrorClassifier>();
        classifier.IsTransient(Arg.Any<Exception>()).Returns(true);
        var repository = new FakeTickRepository(
            (_, _) => Task.FromException<int>(new TimeoutException("database is down")));

        var writerOptions = WriterOptions();
        writerOptions.Retry = new RetryOptions
        {
            BaseDelay = TimeSpan.FromMilliseconds(10),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        };

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            classifier,
            writerOptions,
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        for (var n = 1; n <= 5; n++)
        {
            await buffer.OfferAsync(Tick(n), CancellationToken.None);
        }

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await WaitUntilAsync(() => stats.WriteRetries >= 3, TimeSpan.FromSeconds(5));

        buffer.Complete();
        cts.Cancel();
        await run;

        Assert.Equal(0, stats.TicksWritten);
        Assert.Equal(0, stats.TicksPoisoned);
        Assert.Equal(5, stats.TicksDropped);
        Assert.Equal(0, stats.Snapshot().Unaccounted);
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
