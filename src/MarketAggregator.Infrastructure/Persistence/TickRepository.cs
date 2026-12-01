using System.Globalization;
using System.Text;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using Npgsql;
using NpgsqlTypes;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed class TickRepository : ITickRepository
{
    private static readonly CompositeFormat InsertSqlFormat = CompositeFormat.Parse("""
        INSERT INTO {0} (id, source, ticker, price, volume, "timestamp", received_at)
        SELECT * FROM unnest(@ids, @sources, @tickers, @prices, @volumes, @timestamps, @received_ats)
        ON CONFLICT (id, "timestamp") DO NOTHING
        RETURNING 1
        """);

    private readonly NpgsqlDataSource _dataSource;
    private readonly string _insertSql;

    public TickRepository(NpgsqlDataSource dataSource, PostgresOptions options)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(options);

        _dataSource = dataSource;

        _insertSql = string.Format(CultureInfo.InvariantCulture, InsertSqlFormat, QuoteIdentifier(options.TableName));
    }

    public async Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ticks);

        if (ticks.Count == 0)
        {
            return 0;
        }

        var columns = ProjectColumns(ticks);

        await using var command = _dataSource.CreateCommand(_insertSql);
        AddArrayParameter(command, "ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, columns.Ids);
        AddArrayParameter(command, "sources", NpgsqlDbType.Array | NpgsqlDbType.Text, columns.Sources);
        AddArrayParameter(command, "tickers", NpgsqlDbType.Array | NpgsqlDbType.Text, columns.Tickers);
        AddArrayParameter(command, "prices", NpgsqlDbType.Array | NpgsqlDbType.Numeric, columns.Prices);
        AddArrayParameter(command, "volumes", NpgsqlDbType.Array | NpgsqlDbType.Numeric, columns.Volumes);
        AddArrayParameter(command, "timestamps", NpgsqlDbType.Array | NpgsqlDbType.Timestamp, columns.Timestamps);
        AddArrayParameter(command, "received_ats", NpgsqlDbType.Array | NpgsqlDbType.Timestamp, columns.ReceivedAts);

        var inserted = 0;

        await using var reader = await command.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            inserted++;
        }

        return inserted;
    }

    private static Columns ProjectColumns(IReadOnlyList<Tick> ticks)
    {
        var count = ticks.Count;
        var columns = new Columns(count);

        for (var i = 0; i < count; i++)
        {
            var tick = ticks[i];

            columns.Ids[i] = tick.Id.IsEmpty
                ? TickId.Compute(TickDeduplicationKey.From(tick)).Value
                : tick.Id.Value;
            columns.Sources[i] = tick.Source;
            columns.Tickers[i] = tick.Ticker;
            columns.Prices[i] = tick.Price;
            columns.Volumes[i] = tick.Volume;

            columns.Timestamps[i] = AsUtcColumn(TickDeduplicationKey.TruncateToMicroseconds(tick.Timestamp).UtcDateTime);
            columns.ReceivedAts[i] = AsUtcColumn(tick.ReceivedAt.UtcDateTime);
        }

        return columns;
    }

    private static void AddArrayParameter<T>(NpgsqlCommand command, string name, NpgsqlDbType type, T[] values)
        => command.Parameters.Add(new NpgsqlParameter(name, type) { Value = values });

    private static DateTime AsUtcColumn(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    private static string QuoteIdentifier(string name)
        => '"' + name.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';

    private sealed class Columns(int count)
    {
        public Guid[] Ids { get; } = new Guid[count];

        public string[] Sources { get; } = new string[count];

        public string[] Tickers { get; } = new string[count];

        public decimal[] Prices { get; } = new decimal[count];

        public decimal[] Volumes { get; } = new decimal[count];

        public DateTime[] Timestamps { get; } = new DateTime[count];

        public DateTime[] ReceivedAts { get; } = new DateTime[count];
    }
}
