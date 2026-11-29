using System.Threading;
using System.Threading.Tasks;

namespace MarketAggregator.Core.Abstractions;

public interface IOverflowStrategy<T>
{
    string Name { get; }
    ValueTask<bool> TryOfferAsync(T item, CancellationToken ct = default);
}