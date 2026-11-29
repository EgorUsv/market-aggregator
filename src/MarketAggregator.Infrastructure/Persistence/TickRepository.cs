using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using Npgsql;
using NpgsqlTypes;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed class TickRepository : ITickRepository
{
    private readonly string _connectionString;

    public TickRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<int> InsertBatchAsync(IEnumerable<Tick> ticks, CancellationToken ct = default)
    {
        var list = ticks as IReadOnlyList<Tick> ?? ticks.ToList();
        if (list.Count == 0)
            return 0;

        var sources = new string[list.Count];
        var tickers = new string[list.Count];
        var prices = new decimal[list.Count];
        var volumes = new decimal[list.Count];
        var timestamps = new DateTimeOffset[list.Count];
        var receivedAts = new DateTimeOffset[list.Count];

        for (int i = 0; i < list.Count; i++)
        {
            var t = list[i];
            sources[i] = t.Source;
            tickers[i] = t.Ticker;
            prices[i] = t.Price;
            volumes[i] = t.Volume;
            timestamps[i] = t.Timestamp;
            receivedAts[i] = t.ReceivedAt;
        }

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO ticks (source, ticker, price, volume, timestamp, received_at)
            SELECT * FROM unnest(
                @sources::text[],
                @tickers::text[],
                @prices::numeric[],
                @volumes::numeric[],
                @timestamps::timestamptz[],
                @received_ats::timestamptz[]
            )
            ON CONFLICT (source, ticker, timestamp) DO NOTHING;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.Add(new NpgsqlParameter("sources", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = sources });
        cmd.Parameters.Add(new NpgsqlParameter("tickers", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = tickers });
        cmd.Parameters.Add(new NpgsqlParameter("prices", NpgsqlDbType.Array | NpgsqlDbType.Numeric) { Value = prices });
        cmd.Parameters.Add(new NpgsqlParameter("volumes", NpgsqlDbType.Array | NpgsqlDbType.Numeric) { Value = volumes });
        cmd.Parameters.Add(new NpgsqlParameter("timestamps", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = timestamps });
        cmd.Parameters.Add(new NpgsqlParameter("received_ats", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = receivedAts });

        return await cmd.ExecuteNonQueryAsync(ct);
    }
}