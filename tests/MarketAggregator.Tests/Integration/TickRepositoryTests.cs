using MarketAggregator.Core.Model;
using MarketAggregator.Infrastructure.Persistence;
using Npgsql;

namespace MarketAggregator.Tests.Integration;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class TickRepositoryTests(PostgresContainerFixture fixture)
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

    [Fact]
    public async Task InsertBatch_writes_rows_and_returns_inserted_count()
    {
        await fixture.TruncateAsync();

        var ticks = new[] { Tick(1), Tick(2), Tick(3) };
        await using var dataSource = fixture.CreateOptions().BuildDataSource();
        var repository = new TickRepository(dataSource, fixture.CreateOptions());

        var inserted = await repository.InsertBatchAsync(ticks, TestContext.Current.CancellationToken);

        Assert.Equal(3, inserted);
        Assert.Equal(3, await fixture.CountRowsAsync());
    }

    [Fact]
    public async Task InsertBatch_deduplicates_on_primary_key_and_returns_only_new_rows()
    {
        await fixture.TruncateAsync();

        var ticks = new[] { Tick(1), Tick(2) };
        await using var dataSource = fixture.CreateOptions().BuildDataSource();
        var repository = new TickRepository(dataSource, fixture.CreateOptions());

        Assert.Equal(2, await repository.InsertBatchAsync(ticks, TestContext.Current.CancellationToken));

        var secondBatch = new[] { Tick(1), Tick(2), Tick(3) };
        var inserted = await repository.InsertBatchAsync(secondBatch, TestContext.Current.CancellationToken);

        Assert.Equal(1, inserted);
        Assert.Equal(3, await fixture.CountRowsAsync());
    }

    [Fact]
    public async Task InsertBatch_computes_id_when_tick_has_empty_id()
    {
        await fixture.TruncateAsync();

        var tick = Tick(1) with { Id = TickId.Empty };
        await using var dataSource = fixture.CreateOptions().BuildDataSource();
        var repository = new TickRepository(dataSource, fixture.CreateOptions());

        var inserted = await repository.InsertBatchAsync([tick], TestContext.Current.CancellationToken);

        Assert.Equal(1, inserted);

        var again = await repository.InsertBatchAsync([tick], TestContext.Current.CancellationToken);
        Assert.Equal(0, again);
    }

    [Fact]
    public async Task InsertBatch_returns_zero_for_empty_batch()
    {
        await using var dataSource = fixture.CreateOptions().BuildDataSource();
        var repository = new TickRepository(dataSource, fixture.CreateOptions());
        Assert.Equal(0, await repository.InsertBatchAsync([], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InsertBatch_surfaces_postgres_errors_for_a_missing_table()
    {
        var options = fixture.CreateOptions();
        options.TableName = "does_not_exist";
        await using var dataSource = options.BuildDataSource();
        var repository = new TickRepository(dataSource, options);

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => repository.InsertBatchAsync([Tick(1)], TestContext.Current.CancellationToken));

        Assert.Equal("42P01", exception.SqlState);
    }
}
