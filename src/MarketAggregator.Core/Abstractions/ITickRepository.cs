using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface ITickRepository
{
    Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default);
}
