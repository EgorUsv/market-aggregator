using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class FakeTickRepository : MarketAggregator.Core.Abstractions.ITickRepository
{
    private readonly Func<IReadOnlyList<Tick>, CancellationToken, Task<int>> _handler;

    public FakeTickRepository(Func<IReadOnlyList<Tick>, CancellationToken, Task<int>>? handler = null)
        => _handler = handler ?? ((ticks, _) => Task.FromResult(ticks.Count));

    public List<IReadOnlyList<Tick>> Batches { get; } = [];

    public int CallCount { get; private set; }

    public Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default)
    {
        CallCount++;
        Batches.Add(ticks);
        return _handler(ticks, ct);
    }
}
