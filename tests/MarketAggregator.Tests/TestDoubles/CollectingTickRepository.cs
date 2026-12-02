using System.Collections.Concurrent;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class CollectingTickRepository : ITickRepository
{
    private readonly ConcurrentQueue<Tick> _ticks = new();
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public IReadOnlyList<Tick> Snapshot() => _ticks.ToArray();

    public Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default)
    {
        foreach (var tick in ticks)
        {
            _ticks.Enqueue(tick);
        }

        Interlocked.Add(ref _count, ticks.Count);
        return Task.FromResult(ticks.Count);
    }
}
