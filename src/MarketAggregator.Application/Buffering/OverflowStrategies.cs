using System.Threading.Channels;
using MarketAggregator.Core.Abstractions;

namespace MarketAggregator.Application.Buffering;

public static class OverflowStrategies
{
    public static IOverflowStrategy<T> Create<T>(Func<bool> isClosed) => new DropOldestOverflowStrategy<T>(isClosed);
}

internal sealed class DropOldestOverflowStrategy<T>(Func<bool> isClosed) : IOverflowStrategy<T>
{
    public string Name => "DropOldest";

    public ValueTask<OverflowDecision> OfferAsync(
        ChannelWriter<T> writer,
        ChannelReader<T> reader,
        T item,
        CancellationToken ct)
    {
        var evicted = false;

        while (true)
        {
            if (writer.TryWrite(item))
            {
                return new(evicted ? OverflowDecision.DroppedOldest : OverflowDecision.Accepted);
            }

            if (isClosed() || evicted)
            {
                return new(evicted ? OverflowDecision.ClosedAfterEviction : OverflowDecision.Closed);
            }

            if (reader.TryRead(out _))
            {
                evicted = true;
            }
        }
    }
}
