using System.Globalization;
using MarketAggregator.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MarketAggregator.Tests.Integration;

public sealed class PostgresContainerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("market_aggregator")
        .WithUsername("aggregator")
        .WithPassword("aggregator")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        var initializer = new SchemaInitializer(
            dataSource,
            new PostgresWriteErrorClassifier(),
            TimeProvider.System,
            NullLogger<SchemaInitializer>.Instance);
        await initializer.InitializeAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    public PostgresOptions CreateOptions() => new()
    {
        ConnectionString = WithShortTimeout(ConnectionString),
        TableName = "ticks",
        CommandTimeout = TimeSpan.FromSeconds(5),
        Pooling = true,
        MinPoolSize = 0,
        MaxPoolSize = 4,
    };

    public async Task TruncateAsync()
    {
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var command = dataSource.CreateCommand("TRUNCATE ticks");
        await command.ExecuteNonQueryAsync();
    }

    public async Task<int> CountRowsAsync()
    {
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var command = dataSource.CreateCommand("SELECT count(*) FROM ticks");
        return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private static string WithShortTimeout(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Timeout = 2,
        };

        return builder.ConnectionString;
    }
}
