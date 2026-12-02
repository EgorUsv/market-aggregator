using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Infrastructure.Persistence;
using MarketAggregator.Tests.Support;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace MarketAggregator.Tests.Integration;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class DatabaseFailureIntegrationTests(PostgresContainerFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static Tick Tick(int n, decimal? price = null) => new()
    {
        Source = "alpha",
        Ticker = "BTC/USD",
        Price = price ?? 100m + n,
        Volume = 1m,
        Timestamp = Now.AddMilliseconds(n),
        ReceivedAt = Now,
    };

    [Fact]
    public async Task Schema_is_created_on_the_first_write_when_it_was_missing_at_startup()
    {
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        await using (var drop = dataSource.CreateCommand("DROP TABLE IF EXISTS ticks CASCADE"))
        {
            await drop.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using var schema = new SchemaInitializer(
            dataSource,
            new PostgresWriteErrorClassifier(),
            TimeProvider.System,
            NullLogger<SchemaInitializer>.Instance);
        var repository = new TickRepository(dataSource, schema);

        var inserted = await repository.InsertBatchAsync([Tick(1), Tick(2)], TestContext.Current.CancellationToken);

        Assert.Equal(2, inserted);
        Assert.True(schema.IsApplied);
        Assert.Equal(2, await fixture.CountRowsAsync());
        await fixture.TruncateAsync();
    }

    [Fact]
    public async Task Row_that_overflows_the_numeric_column_is_isolated_and_the_rest_of_the_batch_is_written()
    {
        await fixture.TruncateAsync();

        var aggregator = new AggregatorOptions
        {
            Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
            Buffer = { Capacity = 100 },
        };
        var writerOptions = new WriterOptions
        {
            BatchSize = 10,
            Linger = TimeSpan.FromMilliseconds(50),
            AttemptTimeout = TimeSpan.FromSeconds(5),
        };

        var stats = new RecordingStats();
        var buffer = new TickBuffer(aggregator, stats, NullLogger<TickBuffer>.Instance);
        var options = fixture.CreateOptions();
        await using var dataSource = options.BuildDataSource();

        var writer = new BatchWriter(
            buffer,
            new TickRepository(dataSource),
            stats,
            new PostgresWriteErrorClassifier(),
            writerOptions,
            TimeProvider.System,
            NullLogger<BatchWriter>.Instance,
            new LogThrottle(TimeProvider.System));

        for (var n = 1; n <= 10; n++)
        {
            await buffer.OfferAsync(n == 4 ? Tick(n, 1e21m) : Tick(n), CancellationToken.None);
        }

        using var cts = new CancellationTokenSource();
        var run = writer.RunAsync(cts.Token);

        await TestHelpers.WaitUntilAsync(
            () => stats.TicksWritten + stats.TicksPoisoned == 10,
            TimeSpan.FromSeconds(20),
            TestContext.Current.CancellationToken);

        cts.Cancel();
        await run;

        Assert.Equal(9, stats.TicksWritten);
        Assert.Equal(1, stats.TicksPoisoned);
        Assert.Equal(9, await fixture.CountRowsAsync());
    }
}
