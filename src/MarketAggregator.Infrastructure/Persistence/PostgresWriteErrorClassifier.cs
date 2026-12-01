using MarketAggregator.Core.Abstractions;
using Npgsql;
using Polly.CircuitBreaker;
using System.Net.Sockets;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed class PostgresWriteErrorClassifier : IWriteErrorClassifier
{
    public bool IsTransient(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        if (failure is BrokenCircuitException)
        {
            return false;
        }

        for (var error = failure; error is not null; error = error.InnerException)
        {
            if (error is PostgresException postgres)
            {
                return IsTransientState(postgres.SqlState);
            }
        }

        for (var error = failure; error is not null; error = error.InnerException)
        {
            if (error is IOException or SocketException or TimeoutException)
            {
                return true;
            }

            if (error is Polly.ExecutionRejectedException and not BrokenCircuitException)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransientState(string? sqlState) => sqlState switch
    {
        "40001" or "40003" or "40P01" or "55006" or "55P03" or "57P01" or "57P02" or "57P03" => true,
        _ when sqlState is null or { Length: < 2 } => false,

        _ => sqlState[..2] is "08" or "53" or "58",
    };
}
