using System.Threading;
using System.Threading.Tasks;
using MarketAggregator.Core.Abstractions;

namespace MarketAggregator.Infrastructure.Overflow;

public sealed class DropCountingOverflowStrategy<T> : IOverflowStrategy<T>
{
    public string Name => "drop-counting";

    public ValueTask<bool> TryOfferAsync(T item, CancellationToken ct = default)
    {
        return ValueTask.FromResult(false);
    }
}