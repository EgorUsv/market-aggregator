using MarketAggregator.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace MarketAggregator.Tests.Integration;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class SchemaInitializerTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task Initialize_is_idempotent()
    {
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);

        await using (var drop = dataSource.CreateCommand("DROP TABLE IF EXISTS ticks CASCADE"))
        {
            await drop.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var initializer = new SchemaInitializer(
            dataSource,
            new PostgresWriteErrorClassifier(),
            TimeProvider.System,
            NullLogger<SchemaInitializer>.Instance);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);
        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        await fixture.TruncateAsync();
        Assert.Equal(0, await fixture.CountRowsAsync());
    }
}
