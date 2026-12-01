using MarketAggregator.Core.Model;
using MarketAggregator.Application.Services;

namespace MarketAggregator.Application.Ingestion;

public interface ITickConsumer
{
    bool IsAccepting { get; }

    ValueTask<TickProcessOutcome> ConsumeAsync(Tick tick, CancellationToken ct);
}
