using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface ITickRepository
{
    Task<int> InsertBatchAsync(IEnumerable<Tick> ticks, CancellationToken ct = default);
}