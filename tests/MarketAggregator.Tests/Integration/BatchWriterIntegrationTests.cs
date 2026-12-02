using System.Globalization;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Infrastructure.Persistence;
using MarketAggregator.Tests.Support;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace MarketAggregator.Tests.Integration;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class BatchWriterIntegrationTests(PostgresContainerFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static Tick Tick(decimal price) => new()
    {
        Source = "alpha",
        Ticker = "BTC/USD",
        Price = price,
        Volume = 1m,
        Timestamp = Now.AddMilliseconds((int)price),
        ReceivedAt = Now,
    };

    private static AggregatorOptions Aggregator() => new()
    {
        Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
        Buffer = { Capacity = 100 },
    };

    private static WriterOptions FastWriter() => new()
    {
        BatchSize = 1,
        Linger = TimeSpan.FromMilliseconds(20),
        AttemptTimeout = TimeSpan.FromSeconds(1),
        StalledAfter = TimeSpan.FromSeconds(5),
        Retry = new RetryOptions
        {
            BaseDelay = TimeSpan.FromMilliseconds(50),
            MaxDelay = TimeSpan.FromMilliseconds(50),
            UseJitter = false,
        },
        CircuitBreaker = new CircuitBreakerOptions
        {
            FailureRatio = 1.0,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(1),
            BreakDuration = TimeSpan.FromMilliseconds(500),
        },
    };

    [Fact]
    public async Task Holds_batch_during_transient_database_failure_and_writes_after_recovery()
    {
        await fixture.TruncateAsync();

        var stats = new RecordingStats();
        var buffer = new TickBuffer(Aggregator(), stats, NullLogger<TickBuffer>.Instance);
        var options = fixture.CreateOptions();
        await using var dataSource = options.BuildDataSource();
        var realRepository = new TickRepository(dataSource, options);

        var toggled = new ToggledFailureRepository(realRepository);
        var writer = new BatchWriter(
            buffer,
            toggled,
            stats,
            new PostgresWriteErrorClassifier(),
            FastWriter(),
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await buffer.OfferAsync(Tick(101m), CancellationToken.None);
        await TestHelpers.WaitUntilAsync(() => stats.TicksWritten == 1, TimeSpan.FromSeconds(10), cts.Token);

        toggled.Failing = true;
        await buffer.OfferAsync(Tick(102m), CancellationToken.None);

        await TestHelpers.WaitUntilAsync(
            () => stats.WriteRetries >= 1 || stats.TicksPoisoned >= 1,
            TimeSpan.FromSeconds(20),
            cts.Token);

        Assert.Equal(0, stats.TicksPoisoned);
        Assert.Equal(1, stats.TicksWritten);

        toggled.Failing = false;
        await TestHelpers.WaitUntilAsync(() => stats.TicksWritten == 2, TimeSpan.FromSeconds(30), cts.Token);

        cts.Cancel();
        await run;

        Assert.Equal(2, stats.TicksWritten);
        Assert.Equal(0, stats.TicksPoisoned);
        Assert.Equal(2, await fixture.CountRowsAsync());
        Assert.Equal("101,102", await ReadPricesAsync());
    }

    private async Task<string> ReadPricesAsync()
    {
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        await using var command = dataSource.CreateCommand("SELECT price FROM ticks ORDER BY price");

        var prices = new List<decimal>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            prices.Add(reader.GetDecimal(0));
        }

        return string.Join(",", prices.Select(p => p.ToString("G29", CultureInfo.InvariantCulture)));
    }

    private sealed class ToggledFailureRepository(ITickRepository inner) : ITickRepository
    {
        private volatile bool _failing;

        public bool Failing
        {
            get => _failing;
            set => _failing = value;
        }

        public Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default)
            => _failing
                ? Task.FromException<int>(TransientConnectionFailure())
                : inner.InsertBatchAsync(ticks, ct);

        private static PostgresException TransientConnectionFailure()
            => new("connection to server failed", "FATAL", "FATAL", "08006");
    }
}
